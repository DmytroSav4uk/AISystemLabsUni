namespace StreetFighterML.Components.Services;

public sealed record ScreenCrops(float[] Left, float[] Right);

public interface IScreenCapture
{
    bool IsSupported { get; }
    ScreenCrops? Capture();
}