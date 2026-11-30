namespace StreetFighterML.Components.Services;

public sealed class UnsupportedScreenCapture : IScreenCapture
{
    public bool IsSupported => false;
    public ScreenCrops? Capture() => null;
}