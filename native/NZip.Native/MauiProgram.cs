using CommunityToolkit.Maui;
using NZip.Native.Services;

namespace NZip.Native;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().UseMauiCommunityToolkit();
        builder.Services.AddSingleton<ArchiveService>();
        builder.Services.AddSingleton<MainPage>();
        return builder.Build();
    }
}
