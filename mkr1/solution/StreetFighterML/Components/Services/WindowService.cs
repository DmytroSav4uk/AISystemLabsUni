using StreetFighterML.Views;

namespace StreetFighterML.Components.Services;

public class WindowService : IWindowService
{
    private Window? _liveSupportWindow;

    public void OpenLiveSupport()
    {
        if (_liveSupportWindow is not null)
        {
            Application.Current!.ActivateWindow(_liveSupportWindow);
            return;
        }

        _liveSupportWindow = new Window(new LiveSupportPage())
        {
            Title = "Live Support",
            Width = 420,
            Height = 640
        };

        _liveSupportWindow.Destroying += (_, _) => _liveSupportWindow = null;

_liveSupportWindow.HandlerChanged += (s, _) =>
{
    if (s is Window w && w.Handler?.PlatformView is Microsoft.UI.Xaml.Window native)
    {
        if (native.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
        }
    }
};

        Application.Current!.OpenWindow(_liveSupportWindow);
    }
}