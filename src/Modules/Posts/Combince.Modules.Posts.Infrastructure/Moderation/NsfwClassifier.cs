using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace Combince.Modules.Posts.Infrastructure.Moderation;

/// <summary>
/// Çıplaklık/müstehcenlik sınıflandırıcısı: Falconsai/nsfw_image_detection (ViT, Apache-2.0) modelinin
/// int8 ONNX sürümü (huggingface.co/onnx-community/nsfw_image_detection-ONNX, onnx/model_quantized.onnx).
/// Sınıflar: 0 = normal, 1 = nsfw. Ön işleme (ViTFeatureExtractor): 224x224'e çift doğrusal ölçekleme,
/// [0,1]'e indirgeme, ortalama 0.5 / sapma 0.5 normalizasyonu, NCHW.
/// InferenceSession iş parçacığı güvenlidir; sınıf tekil (singleton) kullanılır.
/// </summary>
public sealed class NsfwClassifier : IDisposable
{
    private const int Size = 224;
    private const int NsfwIndex = 1;

    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly bool _batched;

    public NsfwClassifier(string modelPath)
    {
        var options = new SessionOptions { IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };
        _session = new InferenceSession(modelPath, options);
        var input = _session.InputMetadata.First();
        _inputName = input.Key;
        _batched = input.Value.Dimensions.Length == 4;
    }

    /// <summary>Resmin müstehcen olma olasılığını (0…1) döndürür. Çözülemeyen (bozuk/desteklenmeyen) dosyada null.</summary>
    public float? NsfwProbability(byte[] imageBytes)
    {
        if (imageBytes.Length == 0) return null;
        using var codec = SKCodec.Create(new SKMemoryStream(imageBytes));
        if (codec is null) return null;
        using var source = SKBitmap.Decode(codec);
        if (source is null || source.Width == 0 || source.Height == 0) return null;

        using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(_inputName, ToTensor(source, _batched)) });
        var logits = results.First().AsEnumerable<float>().ToArray();
        if (logits.Length <= NsfwIndex) return null;
        return Softmax(logits)[NsfwIndex];
    }

    private static DenseTensor<float> ToTensor(SKBitmap source, bool batched)
    {
        // ViT kırpmaz: resim en-boy oranı bozularak doğrudan 224x224'e ölçeklenir (eğitimdeki gibi)
        using var target = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var canvas = new SKCanvas(target))
        using (var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium, IsAntialias = true })
        {
            canvas.Clear(SKColors.Black);
            canvas.DrawBitmap(source, new SKRect(0, 0, Size, Size), paint);
        }

        // CHW düzeninde düz dizi: önce tüm R, sonra G, sonra B; (x/255 - 0.5) / 0.5 = x/127.5 - 1
        const int plane = Size * Size;
        var data = new float[3 * plane];
        var pixels = target.GetPixelSpan();
        for (int p = 0; p < plane; p++)
        {
            int i = p * 4;
            data[p] = pixels[i] / 127.5f - 1f;
            data[plane + p] = pixels[i + 1] / 127.5f - 1f;
            data[2 * plane + p] = pixels[i + 2] / 127.5f - 1f;
        }
        int[] shape = batched ? new[] { 1, 3, Size, Size } : new[] { 3, Size, Size };
        return new DenseTensor<float>(data, shape);
    }

    private static float[] Softmax(float[] logits)
    {
        var max = logits.Max();
        var exp = logits.Select(v => MathF.Exp(v - max)).ToArray();
        var sum = exp.Sum();
        return exp.Select(v => v / sum).ToArray();
    }

    public void Dispose() => _session.Dispose();
}
