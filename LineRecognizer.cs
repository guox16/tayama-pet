using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.AI.MachineLearning;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

// Use the original line boxes, before padding for recognition.
sealed class OcrParagraphs {
    readonly StringBuilder text = new StringBuilder();
    Rect previous;
    string last;
    static readonly Regex structured = new Regex(@"^(?:[-*•·●]|\d+[.)、])\s*|[{}=;]|://");

    public static Rect Bounds(OcrLine line) {
        var row = Rect.Empty;
        foreach (var word in line.Words) {
            var box = word.BoundingRect;
            row.Union(new Rect(box.X, box.Y, box.Width, box.Height));
        }
        return row;
    }

    public void Add(Rect row, string line) {
        line = line.Trim();
        if (line.Length == 0) return;
        if (last != null) text.Append(Separator(row, line));
        text.Append(line);
        previous = row;
        last = line;
    }

    string Separator(Rect row, string line) {
        string newline = Environment.NewLine;
        if (row.IsEmpty || previous.IsEmpty) return newline;
        double height = Math.Max(previous.Height, row.Height);
        double gap = row.Top - previous.Bottom;
        if (gap >= height) return newline;
        if (gap < -height * .15 || Math.Abs(row.Left - previous.Left) > height * .65 ||
            Math.Min(previous.Height, row.Height) < height * .7 ||
            previous.Width < height * 8 || structured.IsMatch(last) || structured.IsMatch(line))
            return newline;

        char end = last[last.Length - 1], start = line[0];
        if ("。！？.!?：:；".IndexOf(end) >= 0) return newline;
        bool chinese = Regex.IsMatch(last, @"[\u3400-\u9fff]");
        if (!chinese && !Char.IsLower(start) && ",，-".IndexOf(end) < 0) return newline;
        if (end == '-' || "，、（".IndexOf(end) >= 0 || "，。！？、）".IndexOf(start) >= 0 ||
            (end >= 0x3400 && start >= 0x3400)) return "";
        return " ";
    }

    public override string ToString() { return text.ToString(); }
}

// PP-OCRv4 recognition runs locally on the text lines located by Windows OCR.
sealed class LineRecognizer {
    static readonly Lazy<LineRecognizer> shared = new Lazy<LineRecognizer>(() => new LineRecognizer());
    readonly LearningModelSession session;
    readonly string input, output;
    readonly string[] alphabet;

    LineRecognizer() {
        using (var resource = typeof(LineRecognizer).Assembly.GetManifestResourceStream("recognizer")) {
            if (resource == null) return;
            using (var stream = new InMemoryRandomAccessStream())
            using (var writer = new DataWriter(stream)) {
                var bytes = new System.IO.BinaryReader(resource).ReadBytes((int)resource.Length);
                writer.WriteBytes(bytes);
                var stored = writer.StoreAsync();
                while (stored.Status == Windows.Foundation.AsyncStatus.Started) System.Threading.Thread.Sleep(1);
                if (stored.GetResults() != bytes.Length) throw new System.IO.IOException();
                stream.Seek(0);
                var model = LearningModel.LoadFromStream(RandomAccessStreamReference.CreateFromStream(stream));
                input = model.InputFeatures[0].Name;
                output = model.OutputFeatures[0].Name;
                alphabet = ("\n" + model.Metadata["character"].TrimEnd('\n') + "\n ").Split('\n');
                session = new LearningModelSession(model);
            }
        }
    }

    public static string TryRead(BitmapSource image, OcrResult layout, System.Threading.CancellationToken token) {
        try {
            var reader = shared.Value;
            if (reader.session == null) return null;
            lock (reader) {
                var rows = new List<Rect>();
                foreach (var line in layout.Lines) {
                    var row = OcrParagraphs.Bounds(line);
                    if (row.IsEmpty) continue;
                    if (rows.Count > 0) {
                        var prev = rows[rows.Count - 1];
                        double overlap = Math.Min(prev.Bottom, row.Bottom) - Math.Max(prev.Top, row.Top);
                        if (overlap > Math.Min(prev.Height, row.Height) * .65 && row.Left >= prev.Right &&
                            row.Left - prev.Right < prev.Height * 3) {
                            rows[rows.Count - 1] = Rect.Union(prev, row);
                            continue;
                        }
                    }
                    rows.Add(row);
                }
                var text = new OcrParagraphs();
                foreach (var row in rows) {
                    token.ThrowIfCancellationRequested();
                    var bounds = row;
                    bounds.Inflate(row.Height * .35, row.Height * .17);
                    bounds.Intersect(new Rect(0, 0, image.PixelWidth, image.PixelHeight));
                    var line = reader.Recognize(new CroppedBitmap(image, new Int32Rect((int)bounds.X, (int)bounds.Y,
                        (int)bounds.Width, (int)bounds.Height)));
                    if (String.IsNullOrEmpty(line)) return null;
                    text.Add(row, line);
                }
                return text.ToString();
            }
        } catch (OperationCanceledException) { throw; }
        catch (Exception ex) {
            System.Diagnostics.Debug.WriteLine(ex);
            return null;
        }
    }

    string Recognize(BitmapSource line) {
        const int height = 48;
        int width = Math.Max(8, (int)Math.Round(line.PixelWidth * 48.0 / line.PixelHeight));
        if (width > 4096) return null;
        var scaled = new TransformedBitmap(line, new ScaleTransform((double)width / line.PixelWidth, 48.0 / line.PixelHeight));
        int stride = Math.Max(320, (width + 7) / 8 * 8);
        var pixels = new byte[width * height * 4];
        new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, width * 4, 0);
        // The model expects BGR planes in [-1,1], with zero padding on the right.
        var values = new float[3 * height * stride];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                for (int c = 0; c < 3; c++)
                    values[(c * height + y) * stride + x] = pixels[(y * width + x) * 4 + c] / 127.5f - 1;
        var binding = new LearningModelBinding(session);
        binding.Bind(input, TensorFloat.CreateFromArray(new long[] { 1, 3, height, stride }, values));
        var scores = (TensorFloat)session.Evaluate(binding, "").Outputs[output];
        int count = alphabet.Length;
        if (scores.Shape[2] != count) throw new InvalidOperationException("字表与模型不匹配");
        var data = scores.GetAsVectorView().ToArray();
        // CTC blank is index zero. Consecutive identical peaks represent one character.
        var text = new StringBuilder();
        int last = 0, previous = -1;
        bool space = false;
        for (int i = 0; i < data.Length; i += count) {
            int best = 0;
            for (int j = 1; j < count; j++) if (data[i+j] > data[i+best]) best = j;
            if (best != 0 && best != last) {
                string symbol = alphabet[best];
                if (symbol == " ") space = true;
                else {
                    int center = Math.Min(width - 1, i / count * 8 + 4);
                    if (previous >= 0) {
                        int gap = BlankWidth(pixels, width, previous, center);
                        bool mixed = (text[text.Length - 1] >= 0x3400) != (symbol[0] >= 0x3400);
                        if (space || gap >= (mixed ? 10 : 14))
                            text.Append(' ', gap < 21 ? 1 : Math.Min(16, (gap + 1) / 10));
                    }
                    text.Append(symbol);
                    previous = center;
                    space = false;
                }
            }
            last = best;
        }
        // A narrow vertical stroke in an acronym is frequently decoded as lowercase L.
        // Keep ordinary mixed-case words and isolated letters untouched.
        var value = System.Text.RegularExpressions.Regex.Replace(text.ToString(),
            @"(?<=[A-Z]{2})l(?=[^a-z]|$)", "I");
        return System.Text.RegularExpressions.Regex.Replace(value, @"(?<=[a-z])(?:lD|Al)(?=\b|_)", m => m.Value == "Al" ? "AI" : "ID");
    }

    // Estimate white space from the actual columns between adjacent model peaks.
    // Vertical contrast works on both light and dark backgrounds.
    static int BlankWidth(byte[] pixels, int width, int start, int end) {
        int longest = 0, run = 0;
        for (int x = start; x < end; x++) {
            int min = 255, max = 0;
            for (int y = 0; y < 48; y++) {
                int p = (y * width + x) * 4;
                int light = (pixels[p] + 2 * pixels[p+1] + pixels[p+2]) / 4;
                min = Math.Min(min, light);
                max = Math.Max(max, light);
            }
            run = max - min < 48 ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        return longest;
    }
}
