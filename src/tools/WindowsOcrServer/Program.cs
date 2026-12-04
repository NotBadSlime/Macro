using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;

var engineCache = new Dictionary<string, OcrEngine?>(StringComparer.OrdinalIgnoreCase);
Console.WriteLine("ready");
Console.Out.Flush();

while (await Console.In.ReadLineAsync() is { } line)
{
    line = NormalizeInputLine(line);
    if (string.IsNullOrWhiteSpace(line))
    {
        continue;
    }

    try
    {
        using var document = JsonDocument.Parse(line);
        if (document.RootElement.TryGetProperty("command", out var command)
            && string.Equals(command.GetString(), "exit", StringComparison.OrdinalIgnoreCase))
        {
            break;
        }

        var request = JsonSerializer.Deserialize<OcrRequest>(line, JsonContext.Default.OcrRequest);
        if (request is null || request.Width <= 0 || request.Height <= 0 || string.IsNullOrWhiteSpace(request.Pixels))
        {
            WriteResponse(string.Empty, "invalid request");
            continue;
        }

        var engines = GetEngines(request.Language, engineCache);
        if (engines.Count == 0)
        {
            WriteResponse(string.Empty, "windows OCR engine unavailable");
            continue;
        }

        var pixels = Convert.FromBase64String(request.Pixels);
        var candidates = PrepareOcrCandidates(pixels, request.Width, request.Height, request.PreferNumeric).ToArray();
        var bestText = string.Empty;
        var bestScore = int.MinValue;
        IReadOnlyList<OcrTextBoxResponse> bestBoxes = [];
        var numericReadings = new List<NumericReading>();

        foreach (var engine in engines)
        {
            foreach (var candidate in candidates)
            {
                var result = await RecognizeImageAsync(engine, candidate);
                var text = BuildRecognizedText(result);
                if (request.PreferNumeric && NumericReadingKey(text) is { } key)
                {
                    numericReadings.Add(new NumericReading(key, text, result, candidate, engine.RecognizerLanguage.LanguageTag));
                }

                var score = ScoreOcrText(text);
                if (score > bestScore || (score == bestScore && text.Length > bestText.Length))
                {
                    bestScore = score;
                    bestText = text;
                    bestBoxes = BuildOcrBoxes(result, candidate, request.Width, request.Height);
                }
            }
        }

        if (numericReadings.Count > 0)
        {
            var ranked = numericReadings.GroupBy(reading => reading.Key)
                .Select(group => new
                {
                    Reading = group.OrderByDescending(reading => reading.Text.Contains(':') || reading.Text.Contains('：'))
                        .ThenBy(reading => reading.Image.Mode)
                        .ThenBy(reading => reading.Text.Length).First(),
                    Families = group.Select(reading => ReadingFamily(reading.Image.Mode)).Distinct().Count(),
                    Languages = group.Select(reading => reading.Language).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                    Votes = group.Count(),
                    DigitCount = group.Key.Count(char.IsAsciiDigit)
                })
                .OrderByDescending(group => group.Families)
                .ThenByDescending(group => group.Languages)
                .ThenByDescending(group => group.Votes)
                .ThenByDescending(group => group.DigitCount)
                .Take(2).ToArray();
            var best = ranked[0];
            if (ranked.Length > 1 && best.Families == ranked[1].Families && best.Languages == ranked[1].Languages
                && best.Votes == ranked[1].Votes
                && best.DigitCount == ranked[1].DigitCount)
            {
                WriteResponse(string.Empty, "numeric OCR candidates disagree");
                continue;
            }

            bestText = best.Reading.Text;
            bestBoxes = BuildOcrBoxes(best.Reading.Result, best.Reading.Image, request.Width, request.Height);
        }

        if (bestScore == int.MinValue && Math.Max(request.Width, request.Height) < 120)
        {
            var glyph = await RecognizeTinyCropAsync(engines, pixels, request.Width, request.Height);
            if (glyph is not null)
            {
                bestText = glyph.Text;
                bestBoxes = [glyph];
            }
        }

        if (request.PreferNumeric && request.Width <= 80 && request.Height <= 64
            && CanRetryDigitPair(bestText, out var partialDigit)
            && await RecoverDigitPairAsync(engines, pixels, request.Width, request.Height, partialDigit,
                bestBoxes, numericReadings) is { } pair)
        {
            bestText = pair.Text;
            bestBoxes = [pair];
        }

        WriteResponse(bestText, null, bestBoxes);
    }
    catch (Exception ex)
    {
        WriteResponse(string.Empty, ex.Message);
    }
}

static async Task<OcrResult> RecognizeImageAsync(OcrEngine engine, OcrImage image)
{
    using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
        image.Pixels.AsBuffer(), BitmapPixelFormat.Bgra8, image.Width, image.Height, BitmapAlphaMode.Ignore);
    return await engine.RecognizeAsync(bitmap);
}

static IReadOnlyList<OcrEngine> GetEngines(string? language, Dictionary<string, OcrEngine?> cache)
{
    var requested = NormalizeLanguage(language);
    var languageTags = new List<string> { requested };

    var profileEngine = OcrEngine.TryCreateFromUserProfileLanguages();
    if (profileEngine is not null)
    {
        languageTags.Add(profileEngine.RecognizerLanguage.LanguageTag);
    }

    if (requested.StartsWith("zh-", StringComparison.OrdinalIgnoreCase))
    {
        languageTags.Add("zh-Hans-CN");
        languageTags.Add("zh-Hant-TW");
    }

    languageTags.Add("en-US");

    var engines = new List<OcrEngine>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var seenLanguages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var tag in languageTags)
    {
        if (seen.Add(tag) && GetEngine(tag, cache) is { } engine && seenLanguages.Add(engine.RecognizerLanguage.LanguageTag))
        {
            engines.Add(engine);
        }
    }

    return engines;
}

static OcrEngine? GetEngine(string? language, Dictionary<string, OcrEngine?> cache)
{
    var normalized = NormalizeLanguage(language);
    if (cache.TryGetValue(normalized, out var cached))
    {
        return cached;
    }

    OcrEngine? engine = null;
    try
    {
        engine = OcrEngine.TryCreateFromLanguage(new Language(normalized));
    }
    catch
    {
        // Fall back below.
    }

    engine ??= OcrEngine.TryCreateFromUserProfileLanguages();
    cache[normalized] = engine;
    return engine;
}

static string NormalizeLanguage(string? language)
{
    var value = (language ?? string.Empty).Trim();
    return value.ToLowerInvariant() switch
    {
        "" or "ch" or "cn" or "zh" or "zh-cn" or "zh-hans" => "zh-Hans-CN",
        "zh-tw" or "zh-hant" or "tc" => "zh-Hant-TW",
        "en" or "en-us" => "en-US",
        _ => value
    };
}

static string NormalizeInputLine(string line)
{
    var value = line.TrimStart('\uFEFF');
    return value.StartsWith("ï»¿", StringComparison.Ordinal) ? value[3..] : value;
}

static string BuildRecognizedText(OcrResult result)
{
    if (result.Lines.Count == 0)
    {
        return result.Text?.Trim() ?? string.Empty;
    }

    return string.Join(
        '\n',
        result.Lines
            .Select(line => line.Text?.Trim())
            .Where(text => !string.IsNullOrWhiteSpace(text)));
}

static int ScoreOcrText(string text)
{
    if (string.IsNullOrWhiteSpace(text))
    {
        return int.MinValue;
    }

    var trimmed = text.Trim();
    var lettersOrDigits = 0;
    var other = 0;
    foreach (var ch in trimmed)
    {
        if (char.IsLetterOrDigit(ch))
        {
            lettersOrDigits++;
        }
        else if (!char.IsWhiteSpace(ch))
        {
            other++;
        }
    }

    // Prefer recognizable glyphs over longer punctuation/noise from the wrong language engine.
    return (lettersOrDigits * 20) + trimmed.Length - (other * 8);
}

static IEnumerable<OcrImage> PrepareOcrCandidates(byte[] source, int width, int height, bool preferNumeric)
{
    foreach (var mode in Enum.GetValues<OcrPixelMode>())
    {
        if (mode == OcrPixelMode.SmoothGrayscale)
        {
            if (preferNumeric && width <= 160 && height <= 64)
                yield return PrepareSmoothNumericCrop(source, width, height);
            continue;
        }

        var pixels = PrepareOcrPixels(source, width, height, mode, out var preparedWidth, out var preparedHeight);
        yield return pixels.ToImage(preparedWidth, preparedHeight, width, height) with { Mode = mode };
    }
}

static int ReadingFamily(OcrPixelMode mode) => mode switch
{
    OcrPixelMode.Preserve => 0,
    OcrPixelMode.Grayscale or OcrPixelMode.ContrastStretch => 1,
    OcrPixelMode.SmoothGrayscale => 2,
    _ => 3
};

static OcrImage PrepareSmoothNumericCrop(byte[] source, int width, int height)
{
    const int Padding = 32;
    const int Scale = 4;
    const int Channels = 4;
    var outputWidth = width * Scale + Padding * 2;
    var outputHeight = height * Scale + Padding * 2;
    var gray = new byte[width * height];
    var (min, max, average) = EstimateLumaRange(source, width, height);
    var contrast = Math.Max(1, max - min);
    for (var i = 0; i < gray.Length; i++)
    {
        var offset = i * Channels;
        var luma = (source[offset] * 114 + source[offset + 1] * 587 + source[offset + 2] * 299) / 1000;
        var adjusted = Math.Clamp((luma - min) * 255 / contrast, 0, 255);
        gray[i] = (byte)(average < 128 ? 255 - adjusted : adjusted);
    }

    var output = new byte[outputWidth * outputHeight * Channels];
    Array.Fill(output, (byte)255);
    for (var y = 0; y < height * Scale; y++)
    {
        var sourceY = Math.Clamp((y + 0.5) / Scale - 0.5, 0, height - 1);
        var top = (int)sourceY;
        var bottom = Math.Min(top + 1, height - 1);
        var yWeight = sourceY - top;
        for (var x = 0; x < width * Scale; x++)
        {
            var sourceX = Math.Clamp((x + 0.5) / Scale - 0.5, 0, width - 1);
            var left = (int)sourceX;
            var right = Math.Min(left + 1, width - 1);
            var xWeight = sourceX - left;
            var topValue = gray[top * width + left] * (1 - xWeight) + gray[top * width + right] * xWeight;
            var bottomValue = gray[bottom * width + left] * (1 - xWeight) + gray[bottom * width + right] * xWeight;
            var value = (byte)Math.Round(topValue * (1 - yWeight) + bottomValue * yWeight);
            var offset = ((y + Padding) * outputWidth + x + Padding) * Channels;
            output[offset] = output[offset + 1] = output[offset + 2] = value;
        }
    }

    return new OcrImage(output, outputWidth, outputHeight, Scale, Padding, Mode: OcrPixelMode.SmoothGrayscale);
}

static string? NumericReadingKey(string text)
{
    var digits = new StringBuilder(text.Length);
    foreach (var rune in text.Trim().EnumerateRunes())
    {
        if (Rune.IsDigit(rune)) digits.Append((char)('0' + (int)Rune.GetNumericValue(rune)));
        else if (rune.Value is ':' or '：') digits.Append(':');
        else if (Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.SpaceSeparator || rune.Value == '\t')
            digits.Append(' ');
        else return null;
    }

    var reading = Regex.Replace(digits.ToString(), " +", " ");
    if (Regex.IsMatch(reading, @"\A[0-9](?: [0-9])+\z")) return reading.Replace(" ", "");
    var clock = Regex.Match(reading, @"\A([0-9]{1,2})(?: *: *| )([0-5] ?[0-9])\z");
    if (clock.Success) return clock.Groups[1].Value + ":" + clock.Groups[2].Value.Replace(" ", "");
    return Regex.IsMatch(reading, @"\A[0-9]+(?: [0-9]+)*\z") ? reading : null;
}

static bool CanRetryDigitPair(string text, out char? partialDigit)
{
    partialDigit = null;
    foreach (var rune in text.EnumerateRunes())
    {
        if (Rune.IsDigit(rune))
        {
            if (partialDigit is not null) return false;
            partialDigit = (char)('0' + (int)Rune.GetNumericValue(rune));
        }
        else if (!Rune.IsWhiteSpace(rune) && !Rune.IsPunctuation(rune) && !Rune.IsSymbol(rune))
        {
            return false;
        }
    }

    return partialDigit is not null || string.IsNullOrWhiteSpace(text);
}

static async Task<OcrTextBoxResponse?> RecoverDigitPairAsync(
    IReadOnlyList<OcrEngine> engines, byte[] source, int width, int height, char? partialDigit,
    IReadOnlyList<OcrTextBoxResponse> partialBoxes, IReadOnlyList<NumericReading> directReadings)
{
    if (FindDigitPair(source, width, height, compareShapes: partialDigit is not null) is not { } layout)
        return null;

    string? originalPair = null;
    var digitIndex = -1;
    if (partialDigit is char digit)
    {
        var complete = directReadings.Where(reading => reading.Key.Count(char.IsAsciiDigit) >= 2).ToArray();
        originalPair = complete.FirstOrDefault()?.Key;
        if (originalPair is not null && (!IsDigitPair(originalPair) || complete.Any(reading => reading.Key != originalPair)))
            return null;

        digitIndex = FindSurvivingDigitIndex(partialBoxes, digit, layout);
        foreach (var direct in complete)
        {
            if (!CanUsePair(direct.Key, digit, digitIndex, layout)) break;
            var words = direct.Result.Lines.SelectMany(line => line.Words).ToArray();
            if (words.Length == 0) continue;

            var box = ProjectBox(direct.Text, words, direct.Image, width, height, direct.Image.Padding);
            if (layout.CoversBothGlyphs(box)) return box;
        }

        if (!layout.StrongMatch && digitIndex < 0) return null;
    }

    var separator = layout.Separator;
    const int ExtraSpacing = 5;
    var spacedWidth = width + ExtraSpacing;
    var spaced = WidenDigitSeparator(source, width, height, separator, ExtraSpacing);

    string? agreedKey = null;
    OcrTextBoxResponse? reading = null;
    var families = new HashSet<int>();
    foreach (var candidate in PrepareOcrCandidates(spaced, spacedWidth, height, preferNumeric: true))
    {
        foreach (var engine in engines)
        {
            var result = await RecognizeImageAsync(engine, candidate);
            var text = BuildRecognizedText(result);
            if (NumericReadingKey(text) is not { } key || !IsDigitPair(key))
                continue;
            if (agreedKey is not null && agreedKey != key)
                return null;

            var words = result.Lines.SelectMany(line => line.Words).ToArray();
            if (words.Length == 0) continue;

            agreedKey = key;
            families.Add(ReadingFamily(candidate.Mode));
            var box = ProjectBox(text, words, candidate, spacedWidth, height, candidate.Padding);
            var left = RestoreX(box.Left);
            var right = RestoreX(box.Left + box.Width);
            reading ??= new OcrTextBoxResponse(box.Text, left, box.Top, Math.Max(1, right - left), box.Height);
        }
    }

    if (families.Count < 2 || agreedKey is null || reading is null) return null;
    if (partialDigit is null) return agreedKey[0] == agreedKey[1] ? reading : null;
    if (originalPair is not null && agreedKey != originalPair) return null;

    var supported = CanUsePair(agreedKey, partialDigit.Value, digitIndex, layout)
        && (agreedKey[0] != agreedKey[1] || layout.StrongMatch);
    return supported && layout.CoversBothGlyphs(reading) ? reading : null;

    int RestoreX(int x) => x <= separator ? x : Math.Max(separator, x - ExtraSpacing);
}

static bool IsDigitPair(string value) => value.Length == 2 && value.All(char.IsAsciiDigit);

static bool CanUsePair(string pair, char digit, int digitIndex, DigitPairLayout layout) =>
    pair[0] == pair[1]
        ? pair[0] == digit && layout.Similar
        : digitIndex >= 0 && pair[digitIndex] == digit && !layout.StrongMatch;

static int FindSurvivingDigitIndex(IReadOnlyList<OcrTextBoxResponse> boxes, char digit, DigitPairLayout layout)
{
    var singleDigit = digit.ToString();
    var index = -1;
    foreach (var box in boxes)
    {
        if (NumericReadingKey(box.Text) != singleDigit) continue;

        var coversFirst = layout.Contains(box, layout.FirstCenter);
        var coversSecond = layout.Contains(box, layout.SecondCenter);
        if (coversFirst == coversSecond) continue;

        var found = coversFirst ? 0 : 1;
        if (index >= 0 && index != found) return -1;
        index = found;
    }

    return index;
}

static byte[] WidenDigitSeparator(byte[] source, int width, int height, int separator, int extra)
{
    const int Channels = 4;
    var spacedWidth = width + extra;
    var spaced = new byte[spacedWidth * height * Channels];
    var split = separator * Channels;
    var background = source.AsSpan(split, Channels);
    for (var y = 0; y < height; y++)
    {
        var sourceRow = source.AsSpan(y * width * Channels, width * Channels);
        var targetRow = spaced.AsSpan(y * spacedWidth * Channels, spacedWidth * Channels);
        sourceRow[..split].CopyTo(targetRow);
        for (var x = 0; x < extra; x++)
            background.CopyTo(targetRow[(split + x * Channels)..]);
        sourceRow[split..].CopyTo(targetRow[(split + extra * Channels)..]);
    }

    return spaced;
}

static DigitPairLayout? FindDigitPair(byte[] source, int width, int height, bool compareShapes)
{
    if (width < 8 || height < 8) return null;

    var luma = new byte[width * height];
    Span<int> histogram = stackalloc int[256];
    Span<int> border = stackalloc int[256];
    histogram.Clear();
    border.Clear();
    for (var i = 0; i < luma.Length; i++)
    {
        var offset = i * 4;
        var value = (source[offset] * 114 + source[offset + 1] * 587 + source[offset + 2] * 299) / 1000;
        histogram[value]++;
        if (i < width || i >= luma.Length - width || i % width == 0 || i % width == width - 1)
            border[value]++;
        luma[i] = (byte)value;
    }

    var background = LumaPercentile(border, width + height - 2);
    var brighter = LumaPercentile(histogram, luma.Length - 1 - luma.Length / 200) - background;
    var darker = background - LumaPercentile(histogram, luma.Length / 200);
    var contrast = Math.Max(brighter, darker);
    if (contrast < 45) return null;

    var ink = new int[width];
    var tops = Enumerable.Repeat(height, width).ToArray();
    var bottoms = new int[width];
    var direction = brighter >= darker ? 1 : -1;
    var threshold = (contrast * 3 + 4) / 5;
    for (var y = 0; y < height; y++)
    {
        var row = luma.AsSpan(y * width, width);
        var count = 0;
        foreach (var pixel in row)
        {
            if (direction * (pixel - background) >= threshold) count++;
        }
        // Long horizontal HUD lines are not evidence of a glyph.
        if (count * 4 >= width * 3) continue;

        for (var x = 0; x < width; x++)
        {
            if (direction * (row[x] - background) < threshold) continue;
            ink[x]++;
            tops[x] = Math.Min(tops[x], y);
            bottoms[x] = y;
        }
    }

    var runs = new List<(int Left, int Right, int Top, int Bottom)>();
    for (var x = 0; x < width;)
    {
        if (ink[x] < 2) { x++; continue; }
        var left = x;
        var top = height;
        var bottom = 0;
        while (x < width && ink[x] >= 2)
        {
            top = Math.Min(top, tops[x]);
            bottom = Math.Max(bottom, bottoms[x]);
            x++;
        }
        if (x - left >= 3 && bottom - top >= 5) runs.Add((left, x, top, bottom));
    }

    if (runs.Count != 2) return null;
    var first = runs[0];
    var second = runs[1];
    if (Math.Abs(first.Top - second.Top) > 3 || Math.Abs(first.Bottom - second.Bottom) > 3)
        return null;

    var similar = true;
    var strongMatch = true;
    if (compareShapes)
    {
        // Repeated candidates must agree with the visible foreground masks.
        const int SampleSize = 16;
        var overlap = 0;
        var union = 0;
        for (var y = 0; y < SampleSize; y++)
        {
            var firstY = first.Top + (2 * y + 1) * (first.Bottom - first.Top + 1) / (2 * SampleSize);
            var secondY = second.Top + (2 * y + 1) * (second.Bottom - second.Top + 1) / (2 * SampleSize);
            for (var x = 0; x < SampleSize; x++)
            {
                var firstX = first.Left + (2 * x + 1) * (first.Right - first.Left) / (2 * SampleSize);
                var secondX = second.Left + (2 * x + 1) * (second.Right - second.Left) / (2 * SampleSize);
                var firstInk = direction * (luma[firstY * width + firstX] - background) >= threshold;
                var secondInk = direction * (luma[secondY * width + secondX] - background) >= threshold;
                if (firstInk || secondInk) union++;
                if (firstInk && secondInk) overlap++;
            }
        }

        similar = union > 0 && overlap * 3 >= union * 2;
        // A full reading covering both glyphs can resolve small raster differences.
        // With no such reading, require stronger shape agreement before widening.
        strongMatch = union > 0 && overlap * 5 >= union * 4;
    }

    return new DigitPairLayout((first.Right + second.Left) / 2, (first.Left + first.Right) / 2,
        (second.Left + second.Right) / 2,
        (Math.Max(first.Top, second.Top) + Math.Min(first.Bottom, second.Bottom)) / 2, similar, strongMatch);
}

static int LumaPercentile(ReadOnlySpan<int> histogram, int rank)
{
    for (var value = 0; value < histogram.Length; value++)
    {
        rank -= histogram[value];
        if (rank < 0) return value;
    }

    return histogram.Length - 1;
}

// If single crops all return empty, a recognizer may still read isolated glyphs with more context.
// Copies are only used to confirm a reading within one crop, never as the returned text or coordinates.
static async Task<OcrTextBoxResponse?> RecognizeTinyCropAsync(IReadOnlyList<OcrEngine> engines, byte[] source, int width, int height)
{
    foreach (var invert in new[] { false, true })
    {
        var banner = PrepareGlyphBanner(source, width, height, invert);
        foreach (var engine in engines)
        {
            var result = await RecognizeImageAsync(engine, banner);
            if (ReadAgreedGlyphBox(result, banner, width, height) is { } box)
            {
                return box;
            }
        }
    }

    return null;
}

static OcrTextBoxResponse? ReadAgreedGlyphBox(OcrResult result, OcrImage banner, int width, int height)
{
    var readings = new List<OcrTextBoxResponse>();
    var copyWidth = width * banner.Scale;
    for (var left = banner.Padding; left + copyWidth <= banner.Width - banner.Padding; left += banner.CopyStride)
    {
        var rows = result.Lines.Select(line => line.Words.Where(word => word.BoundingRect.X >= left
            && word.BoundingRect.X + word.BoundingRect.Width <= left + copyWidth).ToArray())
            .Where(row => row.Length != 0).ToArray();
        var text = string.Join('\n', rows.Select(row => string.Join(' ', row.Select(word => word.Text))).Where(row => !string.IsNullOrWhiteSpace(row)));
        if (text.Any(char.IsLetterOrDigit))
        {
            readings.Add(ProjectBox(text, rows.SelectMany(row => row).ToArray(), banner, width, height, left));
        }
    }

    return readings.GroupBy(reading => reading.Text, StringComparer.OrdinalIgnoreCase)
        .FirstOrDefault(group => group.Count() >= 2)?.First();
}

static OcrImage PrepareGlyphBanner(byte[] source, int width, int height, bool invert)
{
    const int BytesPerPixel = 4;
    const int Copies = 3;
    const int Gap = 28;
    const int Margin = 48;

    var glyph = PrepareOcrPixels(
        source,
        width,
        height,
        invert ? OcrPixelMode.AutoInvertThreshold : OcrPixelMode.Threshold,
        out var glyphWidth,
        out var glyphHeight);

    // Strip the white padding already added by PrepareOcrPixels so we can re-layout tightly.
    var maxDimension = Math.Max(width, height);
    var innerPadding = maxDimension < 80 ? 40 : 24;
    var contentWidth = Math.Max(1, glyphWidth - innerPadding * 2);
    var contentHeight = Math.Max(1, glyphHeight - innerPadding * 2);

    var bannerWidth = Margin * 2 + Copies * contentWidth + (Copies - 1) * Gap;
    var bannerHeight = Margin * 2 + contentHeight;
    var output = new byte[bannerWidth * bannerHeight * BytesPerPixel];
    for (var i = 0; i < output.Length; i += BytesPerPixel)
    {
        output[i] = 255;
        output[i + 1] = 255;
        output[i + 2] = 255;
        output[i + 3] = 255;
    }

    for (var copy = 0; copy < Copies; copy++)
    {
        var destX = Margin + copy * (contentWidth + Gap);
        var destY = Margin;
        for (var y = 0; y < contentHeight; y++)
        {
            for (var x = 0; x < contentWidth; x++)
            {
                var srcIndex = (((y + innerPadding) * glyphWidth) + (x + innerPadding)) * BytesPerPixel;
                var dstIndex = (((destY + y) * bannerWidth) + (destX + x)) * BytesPerPixel;
                output[dstIndex] = glyph[srcIndex];
                output[dstIndex + 1] = glyph[srcIndex + 1];
                output[dstIndex + 2] = glyph[srcIndex + 2];
                output[dstIndex + 3] = 255;
            }
        }
    }

    return new OcrImage(output, bannerWidth, bannerHeight, contentWidth / width, Margin, contentWidth + Gap);
}

static IReadOnlyList<OcrTextBoxResponse> BuildOcrBoxes(
    OcrResult result,
    OcrImage image,
    int sourceWidth,
    int sourceHeight)
{
    var boxes = new List<OcrTextBoxResponse>();
    foreach (var line in result.Lines)
    {
        var words = line.Words.ToList();
        if (words.Count == 0) continue;

        AddBox(line.Text, words);
        foreach (var word in words)
        {
            AddBox(word.Text, [word]);
        }
    }

    return boxes
        .DistinctBy(box => $"{box.Text}\n{box.Left},{box.Top},{box.Width},{box.Height}", StringComparer.OrdinalIgnoreCase)
        .ToList();

    void AddBox(string? text, IReadOnlyList<OcrWord> words)
    {
        if (string.IsNullOrWhiteSpace(text) || words.Count == 0) return;
        boxes.Add(ProjectBox(text.Trim(), words, image, sourceWidth, sourceHeight, image.Padding));
    }
}

static OcrTextBoxResponse ProjectBox(string text, IReadOnlyList<OcrWord> words, OcrImage image,
    int sourceWidth, int sourceHeight, int horizontalOrigin)
{
    var left = words.Min(word => word.BoundingRect.X);
    var top = words.Min(word => word.BoundingRect.Y);
    var right = words.Max(word => word.BoundingRect.X + word.BoundingRect.Width);
    var bottom = words.Max(word => word.BoundingRect.Y + word.BoundingRect.Height);

    var sourceLeft = Math.Clamp((int)Math.Floor((left - horizontalOrigin) / image.Scale), 0, sourceWidth - 1);
    var sourceTop = Math.Clamp((int)Math.Floor((top - image.Padding) / image.Scale), 0, sourceHeight - 1);
    var sourceRight = Math.Clamp((int)Math.Ceiling((right - horizontalOrigin) / image.Scale), sourceLeft + 1, sourceWidth);
    var sourceBottom = Math.Clamp((int)Math.Ceiling((bottom - image.Padding) / image.Scale), sourceTop + 1, sourceHeight);
    return new OcrTextBoxResponse(text, sourceLeft, sourceTop, sourceRight - sourceLeft, sourceBottom - sourceTop);
}

static byte[] PrepareOcrPixels(byte[] source, int width, int height, OcrPixelMode mode, out int preparedWidth, out int preparedHeight)
{
    const int BytesPerPixel = 4;

    if (width <= 0 || height <= 0)
    {
        preparedWidth = 1;
        preparedHeight = 1;
        return [255, 255, 255, 255];
    }

    var requiredLength = checked(width * height * BytesPerPixel);
    if (source.Length < requiredLength)
    {
        throw new InvalidOperationException("pixel buffer is smaller than width*height*4");
    }

    var maxDimension = Math.Max(width, height);
    // Tiny game HUD glyphs need heavy upscaling before Windows OCR will emit a character.
    var scale = maxDimension switch
    {
        < 48 => 10,
        < 80 => 8,
        < 160 => 6,
        < 320 => 4,
        < 900 => 2,
        _ => 1
    };
    var padding = maxDimension < 80 ? 40 : 24;
    preparedWidth = checked(width * scale + padding * 2);
    preparedHeight = checked(height * scale + padding * 2);

    var (minLuma, maxLuma, averageLuma) = EstimateLumaRange(source, width, height);
    var otsuThreshold = EstimateOtsuThreshold(source, width, height);
    var shouldInvert = mode == OcrPixelMode.AutoInvertThreshold && averageLuma < 128;
    var stretchSpan = Math.Max(1, maxLuma - minLuma);

    var output = new byte[preparedWidth * preparedHeight * BytesPerPixel];
    for (var i = 0; i < output.Length; i += BytesPerPixel)
    {
        output[i] = 255;
        output[i + 1] = 255;
        output[i + 2] = 255;
        output[i + 3] = 255;
    }

    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            var sourceIndex = ((y * width) + x) * BytesPerPixel;
            var b = source[sourceIndex];
            var g = source[sourceIndex + 1];
            var r = source[sourceIndex + 2];
            // The screenshot protocol carries opaque screen colors. The fourth DIB byte is unused.
            var luma = (r * 299 + g * 587 + b * 114) / 1000;
            byte targetB;
            byte targetG;
            byte targetR;
            if (mode == OcrPixelMode.Preserve)
            {
                targetB = b;
                targetG = g;
                targetR = r;
            }
            else if (mode == OcrPixelMode.Grayscale)
            {
                var value = (byte)luma;
                targetB = value;
                targetG = value;
                targetR = value;
            }
            else if (mode == OcrPixelMode.ContrastStretch)
            {
                var stretched = (byte)Math.Clamp(((luma - minLuma) * 255) / stretchSpan, 0, 255);
                targetB = stretched;
                targetG = stretched;
                targetR = stretched;
            }
            else
            {
                // Prefer Otsu for soft/antialiased game fonts; fall back near old fixed cutoff.
                var dark = stretchSpan < 40 ? luma < 210 : luma <= otsuThreshold;
                var value = (byte)(dark ? 0 : 255);
                if (shouldInvert)
                {
                    value = (byte)(255 - value);
                }

                targetB = value;
                targetG = value;
                targetR = value;
            }

            var targetX = padding + x * scale;
            var targetY = padding + y * scale;
            for (var sy = 0; sy < scale; sy++)
            {
                for (var sx = 0; sx < scale; sx++)
                {
                    var targetIndex = (((targetY + sy) * preparedWidth) + targetX + sx) * BytesPerPixel;
                    output[targetIndex] = targetB;
                    output[targetIndex + 1] = targetG;
                    output[targetIndex + 2] = targetR;
                    output[targetIndex + 3] = 255;
                }
            }
        }
    }

    return output;
}

static (int Min, int Max, int Average) EstimateLumaRange(byte[] source, int width, int height)
{
    const int BytesPerPixel = 4;
    var min = 255;
    var max = 0;
    long total = 0;
    var samples = 0;
    var stepX = Math.Max(1, width / 32);
    var stepY = Math.Max(1, height / 32);
    for (var y = 0; y < height; y += stepY)
    {
        for (var x = 0; x < width; x += stepX)
        {
            var index = ((y * width) + x) * BytesPerPixel;
            var b = source[index];
            var g = source[index + 1];
            var r = source[index + 2];
            var luma = (r * 299 + g * 587 + b * 114) / 1000;
            if (luma < min) min = luma;
            if (luma > max) max = luma;
            total += luma;
            samples++;
        }
    }

    return samples == 0 ? (0, 255, 255) : (min, max, (int)(total / samples));
}

static int EstimateOtsuThreshold(byte[] source, int width, int height)
{
    const int BytesPerPixel = 4;
    Span<int> histogram = stackalloc int[256];
    histogram.Clear();
    var stepX = Math.Max(1, width / 64);
    var stepY = Math.Max(1, height / 64);
    var total = 0;
    for (var y = 0; y < height; y += stepY)
    {
        for (var x = 0; x < width; x += stepX)
        {
            var index = ((y * width) + x) * BytesPerPixel;
            var b = source[index];
            var g = source[index + 1];
            var r = source[index + 2];
            var luma = (r * 299 + g * 587 + b * 114) / 1000;
            histogram[luma]++;
            total++;
        }
    }

    if (total == 0)
    {
        return 210;
    }

    var sumAll = 0L;
    for (var i = 0; i < 256; i++)
    {
        sumAll += i * histogram[i];
    }

    var sumBackground = 0L;
    var weightBackground = 0;
    var bestThreshold = 210;
    var bestVariance = -1.0;
    for (var threshold = 0; threshold < 256; threshold++)
    {
        weightBackground += histogram[threshold];
        if (weightBackground == 0)
        {
            continue;
        }

        var weightForeground = total - weightBackground;
        if (weightForeground == 0)
        {
            break;
        }

        sumBackground += threshold * histogram[threshold];
        var meanBackground = sumBackground / (double)weightBackground;
        var meanForeground = (sumAll - sumBackground) / (double)weightForeground;
        var between = weightBackground * (double)weightForeground * (meanBackground - meanForeground) * (meanBackground - meanForeground);
        if (between > bestVariance)
        {
            bestVariance = between;
            bestThreshold = threshold;
        }
    }

    return bestThreshold;
}

static void WriteResponse(string text, string? error, IReadOnlyList<OcrTextBoxResponse>? boxes = null)
{
    var response = JsonSerializer.Serialize(
        new OcrResponse(text, error, boxes ?? []),
        JsonContext.Default.OcrResponse);
    Console.WriteLine(response);
    Console.Out.Flush();
}

public sealed class OcrRequest
{
    public int Width { get; set; }
    public int Height { get; set; }
    public string Pixels { get; set; } = string.Empty;
    public string Language { get; set; } = "ch";
    public bool PreferNumeric { get; set; }
}

public sealed record OcrTextBoxResponse(string Text, int Left, int Top, int Width, int Height);

public sealed record OcrResponse(string Text, string? Error, IReadOnlyList<OcrTextBoxResponse> Boxes);

internal enum OcrPixelMode
{
    Preserve,
    Grayscale,
    ContrastStretch,
    Threshold,
    AutoInvertThreshold,
    SmoothGrayscale
}

internal sealed record NumericReading(string Key, string Text, OcrResult Result, OcrImage Image, string Language);

internal sealed record DigitPairLayout(int Separator, int FirstCenter, int SecondCenter, int CenterY, bool Similar, bool StrongMatch)
{
    internal bool Contains(OcrTextBoxResponse box, int centerX) =>
        box.Left <= centerX && box.Left + box.Width > centerX && box.Top <= CenterY && box.Top + box.Height > CenterY;

    internal bool CoversBothGlyphs(OcrTextBoxResponse box) => Contains(box, FirstCenter) && Contains(box, SecondCenter);
}

internal sealed record OcrImage(byte[] Pixels, int Width, int Height, int Scale, int Padding,
    int CopyStride = 0, OcrPixelMode Mode = OcrPixelMode.Preserve);

internal static class OcrImageExtensions
{
    public static OcrImage ToImage(this byte[] pixels, int width, int height, int sourceWidth, int sourceHeight)
    {
        var maxDimension = Math.Max(sourceWidth, sourceHeight);
        var padding = maxDimension < 80 ? 40 : 24;
        var scale = Math.Max(1, Math.Min(
            (width - padding * 2) / Math.Max(1, sourceWidth),
            (height - padding * 2) / Math.Max(1, sourceHeight)));
        return new OcrImage(pixels, width, height, scale, padding);
    }
}

[JsonSerializable(typeof(OcrRequest))]
[JsonSerializable(typeof(OcrResponse))]
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
internal sealed partial class JsonContext : JsonSerializerContext;
