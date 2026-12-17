using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace StockMind.Services;

public sealed class ProductPhotoEnhancer(IWebHostEnvironment environment, IHttpClientFactory clients) : IDisposable
{
    private const string ModelHash = "8d10d2f3bb75ae3b6d527c77944fc5e7dcd94b29809d47a739a7a728a912b491";
    private const long ModelBytes = 175997641;
    private const int InputSize = 320;
    private readonly SemaphoreSlim gate = new(1, 1);
    private InferenceSession? session;

    public static bool HasSafeDimensions(byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        return codec is not null && codec.Info.Width > 0 && codec.Info.Height > 0
            && (long)codec.Info.Width * codec.Info.Height <= 20_000_000 && codec.FrameCount <= 1;
    }

    public async Task<byte[]> EnhanceAsync(byte[] bytes, bool transparent, bool improveLighting, CancellationToken cancellationToken,
        ProductPhotoRegion? focus = null)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0
            || (long)codec.Info.Width * codec.Info.Height > 20_000_000 || codec.FrameCount > 1)
            throw new ArgumentException("Choose a still product photo up to 20 megapixels.");
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken))
            throw new PhotoEnhancementBusyException();
        try
        {
            var model = await LoadModelAsync(cancellationToken);
            return await Task.Run(() => Process(model, codec, transparent, improveLighting, cancellationToken, focus), cancellationToken);
        }
        finally { gate.Release(); }
    }

    private async Task<InferenceSession> LoadModelAsync(CancellationToken cancellationToken)
    {
        if (session is not null) return session;
        var directory = Path.Combine(environment.ContentRootPath, "App_Data", "ai-models");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "u2net.onnx");
        if (!File.Exists(path))
        {
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".download";
            try
            {
                using var client = clients.CreateClient("product-photo-model");
                using var response = await client.GetAsync(
                    "https://github.com/danielgatis/rembg/releases/download/v0.0.0/u2net.onnx",
                    HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
                await using (var destination = File.Create(temporary))
                {
                    var buffer = new byte[81920];
                    long total = 0;
                    int count;
                    while ((count = await source.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        total += count;
                        if (total > ModelBytes) throw new InvalidDataException("Product photo model download is too large.");
                        await destination.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                    }
                }
                await VerifyModelAsync(temporary, cancellationToken);
                try { File.Move(temporary, path); }
                catch (IOException) when (File.Exists(path)) { /* Another application instance completed setup. */ }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        await VerifyModelAsync(path, cancellationToken);
        using var options = new Microsoft.ML.OnnxRuntime.SessionOptions
        {
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
            InterOpNumThreads = 1,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
        };
        session = new InferenceSession(path, options);
        return session;
    }

    private static async Task VerifyModelAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        if (stream.Length != ModelBytes || !Convert.ToHexString(hash).Equals(ModelHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Product photo model checksum mismatch.");
    }

    private static byte[] Process(InferenceSession model, SKCodec codec, bool transparent, bool improveLighting,
        CancellationToken cancellationToken, ProductPhotoRegion? focus)
    {
        using var decoded = new SKBitmap(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        if (codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success)
            throw new ArgumentException("The photo could not be decoded. Choose another JPG, PNG or WEBP.");
        using var upright = Orient(decoded, codec.EncodedOrigin);
        using var original = Focus(upright, focus);
        using var resized = original.Resize(new SKImageInfo(InputSize, InputSize), new SKSamplingOptions(SKFilterMode.Linear))
            ?? throw new InvalidDataException("Cannot resize the product photo.");
        var pixels = resized.Pixels;
        var maximum = Math.Max(1, pixels.Max(pixel => (int)Math.Max(pixel.Red, Math.Max(pixel.Green, pixel.Blue))));
        var tensor = new DenseTensor<float>([1, 3, InputSize, InputSize]);
        for (var y = 0; y < InputSize; y++)
        for (var x = 0; x < InputSize; x++)
        {
            var pixel = pixels[y * InputSize + x];
            tensor[0, 0, y, x] = (pixel.Red / (float)maximum - .485f) / .229f;
            tensor[0, 1, y, x] = (pixel.Green / (float)maximum - .456f) / .224f;
            tensor[0, 2, y, x] = (pixel.Blue / (float)maximum - .406f) / .225f;
        }
        using var runOptions = new RunOptions();
        using var registration = cancellationToken.Register(() => runOptions.Terminate = true);
        using var results = model.Run([NamedOnnxValue.CreateFromTensor(model.InputNames[0], tensor)], model.OutputNames, runOptions);
        cancellationToken.ThrowIfCancellationRequested();
        var mask = results.First().AsTensor<float>().ToArray();
        var minimum = mask.Min();
        var range = mask.Max() - minimum;
        if (!float.IsFinite(range) || range < .05f)
            throw new ArgumentException("The product could not be separated clearly. Try a photo with the full product in view.");
        using var smallMask = new SKBitmap(InputSize, InputSize, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        smallMask.Pixels = mask.Select(value =>
        {
            var alpha = (byte)Math.Clamp((value - minimum) / range * 255, 0, 255);
            return new SKColor(alpha, alpha, alpha);
        }).ToArray();
        using var fullMask = smallMask.Resize(original.Info, new SKSamplingOptions(SKFilterMode.Linear))
            ?? throw new InvalidDataException("Cannot resize the product mask.");
        var foreground = original.Pixels;
        var matte = fullMask.Pixels;
        int left = original.Width, top = original.Height, right = -1, bottom = -1;
        var found = 0;
        for (var y = 0; y < original.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = 0; x < original.Width; x++)
            {
                var i = y * original.Width + x;
                var pixel = foreground[i];
                var alpha = (byte)Math.Clamp((matte[i].Red - 12) * 255f / 231f, 0, 255);
                alpha = (byte)(alpha * pixel.Alpha / 255);
                if (alpha > 90)
                {
                    left = Math.Min(left, x); top = Math.Min(top, y);
                    right = Math.Max(right, x); bottom = Math.Max(bottom, y); found++;
                }
                byte Light(byte channel) => improveLighting ? (byte)Math.Clamp((channel - 128) * 1.025 + 131, 0, 255) : channel;
                foreground[i] = new SKColor(Light(pixel.Red), Light(pixel.Green), Light(pixel.Blue), alpha);
            }
        }
        if (found < foreground.Length * .005 || right <= left || bottom <= top)
            throw new ArgumentException("No clear product was found. Try a closer photo with a simpler background.");
        original.Pixels = foreground;
        using var output = new SKBitmap(1024, 1024, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(output))
        using (var image = SKImage.FromBitmap(original))
        {
            canvas.Clear(transparent ? SKColors.Transparent : SKColors.White);
            // Leave room around the full product, including the soft edge of its mask.
            var padding = Math.Max(original.Width, original.Height) * .02f;
            var crop = new SKRect(Math.Max(0, left - padding), Math.Max(0, top - padding),
                Math.Min(original.Width, right + 1 + padding), Math.Min(original.Height, bottom + 1 + padding));
            var scale = 880f / Math.Max(crop.Width, crop.Height);
            var width = crop.Width * scale;
            var height = crop.Height * scale;
            var target = SKRect.Create((1024 - width) / 2, (1024 - height) / 2, width, height);
            canvas.DrawImage(image, crop, target, new SKSamplingOptions(SKFilterMode.Linear));
        }
        using var finalImage = SKImage.FromBitmap(output);
        using var encoded = finalImage.Encode(transparent ? SKEncodedImageFormat.Webp : SKEncodedImageFormat.Jpeg, 92);
        if (encoded is null || encoded.Size > 1_572_864)
            throw new InvalidDataException("The enhanced photo could not be prepared within the upload limit.");
        return encoded.ToArray();
    }

    private static SKBitmap Focus(SKBitmap source, ProductPhotoRegion? focus)
    {
        if (focus is null) return source.Copy();
        var left = Math.Clamp((int)(focus.Left * source.Width), 0, source.Width - 1);
        var top = Math.Clamp((int)(focus.Top * source.Height), 0, source.Height - 1);
        var right = Math.Clamp((int)Math.Ceiling(focus.Right * source.Width), left + 1, source.Width);
        var bottom = Math.Clamp((int)Math.Ceiling(focus.Bottom * source.Height), top + 1, source.Height);
        var result = new SKBitmap(right - left, bottom - top, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(result);
        canvas.DrawBitmap(source, -left, -top);
        return result;
    }

    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin orientation)
    {
        var swap = orientation is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var width = swap ? source.Height : source.Width;
        var height = swap ? source.Width : source.Height;
        var scale = Math.Min(1f, 1400f / Math.Max(width, height));
        var output = new SKBitmap(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)),
            SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(scale);
        switch (orientation)
        {
            case SKEncodedOrigin.TopRight: canvas.Translate(width, 0); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: canvas.Translate(width, height); canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Translate(0, height); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.Translate(width, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.Translate(width, height); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, height); canvas.RotateDegrees(270); break;
        }
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, 0, 0);
        return output;
    }

    public void Dispose() { session?.Dispose(); gate.Dispose(); }
}

public sealed class PhotoEnhancementBusyException : Exception;
