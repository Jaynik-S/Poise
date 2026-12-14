using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Plumb;

internal sealed class FaceDetector(SessionOptions options) : IDisposable
{
    private const int Width = 320, Height = 256, Area = Width * Height;
    private readonly InferenceSession session = new(Path.Join(AppContext.BaseDirectory, "Assets", "yunet.onnx"), options);
    private readonly float[] input = new float[3 * Area];

    public Face? Detect(ReadOnlySpan<byte> bgra, int width, int height)
    {
        double scale = Math.Min((double)Width / width, (double)Height / height);
        double left = (Width - width * scale) / 2, top = (Height - height * scale) / 2;
        Array.Clear(input);
        for (int y = 0; y < Height; y++)
        {
            int sy = (int)Math.Floor((y + 0.5 - top) / scale);
            if ((uint)sy >= height) continue;
            for (int x = 0; x < Width; x++)
            {
                int sx = (int)Math.Floor((x + 0.5 - left) / scale);
                if ((uint)sx >= width) continue;
                int source = 4 * (sy * width + sx), target = y * Width + x;
                input[target] = bgra[source];
                input[target + Area] = bgra[source + 1];
                input[target + 2 * Area] = bgra[source + 2];
            }
        }

        var tensor = new DenseTensor<float>(input, [1, 3, Height, Width]);
        using var outputs = session.Run([NamedOnnxValue.CreateFromTensor("input", tensor)]);
        var layers = outputs.ToDictionary(o => o.Name, o => o.AsTensor<float>());
        Face? best = null;
        double bestRank = 0;
        // YuNet predicts offsets in grid cells at three resolutions. Keep the
        // strongest nearby face so small background detections don't take over.
        foreach (var stride in new[] { 8, 16, 32 })
        {
            var cls = layers[$"cls_{stride}"];
            var obj = layers[$"obj_{stride}"];
            var boxes = layers[$"bbox_{stride}"];
            var keypoints = layers[$"kps_{stride}"];
            var columns = Width / stride;
            for (int cell = 0; cell < Area / (stride * stride); cell++)
            {
                double confidence = Math.Sqrt(Math.Clamp(cls.GetValue(cell), 0, 1) * Math.Clamp(obj.GetValue(cell), 0, 1));
                if (confidence < 0.75) continue;
                Joint Point(int n) => new(
                    ((cell % columns + keypoints[0, cell, n * 2]) * stride - Width / 2) / (height * scale),
                    ((cell / columns + keypoints[0, cell, n * 2 + 1]) * stride - top) / (height * scale),
                    confidence);
                var face = new Face(Point(0), Point(1), Point(2), Point(3), Point(4));
                double size = Math.Exp(boxes[0, cell, 3]) * stride / (height * scale);
                var rank = confidence * Math.Sqrt(size) / (1 + Math.Abs(face.Nose.X));
                if (rank > bestRank && face.Valid && size >= 0.095)
                {
                    best = face;
                    bestRank = rank;
                }
            }
        }
        return best;
    }

    public void Dispose()
    {
        session.Dispose();
        Array.Clear(input);
    }
}
