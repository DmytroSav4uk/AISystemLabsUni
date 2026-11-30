using Microsoft.AspNetCore.Components.WebView.Maui;
using StreetFighterML.Components.Shared;

namespace StreetFighterML.Views;

public class LiveSupportPage : ContentPage
{
    public LiveSupportPage()
    {
        var blazorWebView = new BlazorWebView
        {
            HostPage = "wwwroot/index.html"
        };

        blazorWebView.RootComponents.Add(new RootComponent
        {
            Selector = "#app",
            ComponentType = typeof(LiveSupport)
        });

        Content = blazorWebView;
    }

#if WINDOWS
    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        TryExcludeFromCapture();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        TryExcludeFromCapture();
    }

    private void TryExcludeFromCapture()
    {
        if (Window != null)
        {
            WindowCaptureExcluder.ExcludeFromScreenCapture(Window);
        }
    }
#endif
}