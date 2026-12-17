using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Poise;

// Both axes use frame heights as units, with (0,0) at the top center.
public readonly record struct Joint(double X, double Y, double Confidence)
{
    public bool Seen => Confidence >= 0.32 && Y is > 0.015 and < 0.985;
    public double Distance(Joint other) => double.Hypot(X - other.X, Y - other.Y);
}

public sealed record Face(Joint RightEye, Joint LeftEye, Joint Nose, Joint RightMouth, Joint LeftMouth)
{
    public double EyeSpan => RightEye.Distance(LeftEye);
    public bool Valid => RightEye.Seen && LeftEye.Seen && Nose.Seen && RightMouth.Seen && LeftMouth.Seen
        && EyeSpan >= 0.026 && LeftEye.X > RightEye.X
        && (LeftMouth.Y + RightMouth.Y - LeftEye.Y - RightEye.Y) / 2 > EyeSpan * 0.35;
}

public sealed record Pose(Face Head, Joint LeftShoulder = default, Joint RightShoulder = default,
    Joint LeftHip = default, Joint RightHip = default);

public sealed class PoseEstimator : IDisposable
{
    private const int Size = 192;
    private readonly InferenceSession session;
    private readonly FaceDetector detector;
    private readonly int[] rgb = new int[Size * Size * 3];
    private readonly NamedOnnxValue[] inputs;

    public PoseEstimator()
    {
        OrtEnv.Instance().DisableTelemetryEvents();
        using var options = new SessionOptions
        {
            IntraOpNumThreads = 1,
            InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
        };
        session = new InferenceSession(Path.Join(AppContext.BaseDirectory, "Assets", "movenet.onnx"), options);
        detector = new FaceDetector(options);
        inputs = [NamedOnnxValue.CreateFromTensor("input", new DenseTensor<int>(rgb, [1, Size, Size, 3]))];
    }

    public Pose? Estimate(ReadOnlySpan<byte> bgra, int width, int height)
    {
        var head = detector.Detect(bgra, width, height);
        if (head == null) return null;
        // Letterbox the whole frame. Stretching it would change measured angles.
        var side = Math.Max(width, height);
        Array.Clear(rgb);
        for (int y = 0; y < Size; y++)
        {
            int sy = (int)Math.Floor((y + 0.5) * side / Size - (side - height) / 2.0);
            if ((uint)sy >= height) continue;
            for (int x = 0; x < Size; x++)
            {
                int sx = (int)Math.Floor((x + 0.5) * side / Size - (side - width) / 2.0);
                if ((uint)sx >= width) continue;
                int src = (sy * width + sx) * 4;
                int dst = (y * Size + x) * 3;
                rgb[dst] = bgra[src + 2];
                rgb[dst + 1] = bgra[src + 1];
                rgb[dst + 2] = bgra[src];
            }
        }
        using var results = session.Run(inputs);
        var output = results.First().AsTensor<float>();
        Joint Read(int i)
        {
            var x = (output[0, 0, i, 1] - 0.5) * side / height;
            var y = (output[0, 0, i, 0] - 0.5) * side / height + 0.5;
            var confidence = Math.Abs(x) < 0.49 * width / height ? output[0, 0, i, 2] : 0;
            return new(x, y, confidence);
        }
        var nose = Read(0);
        if (nose.Confidence < 0.18 || nose.Distance(head.Nose) > head.EyeSpan * 0.95)
            return new(head);
        return new(head, Read(5), Read(6), Read(11), Read(12));
    }

    public void Dispose()
    {
        session.Dispose();
        detector.Dispose();
        Array.Clear(rgb);
    }
}
