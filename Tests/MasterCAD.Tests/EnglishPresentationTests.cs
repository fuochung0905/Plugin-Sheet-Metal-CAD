#if MYCAD
using System.Runtime.CompilerServices;
using AutoCAD.Shared.Localization;
using MyCAD.AutoCAD.Compat;
using Xunit;

namespace MasterCAD.Tests;

public sealed class EnglishPresentationTests
{
    [Fact]
    public void HostTranslatesCommandMessagesAndKeepsLineBreaks()
    {
        RuntimeHelpers.RunModuleConstructor(typeof(EnglishPresentation).Module.ModuleHandle);
        Assert.Equal("\n[MIRROR_ASSY] Two points coincide.\n",
            MyCadCompatRuntime.PresentText("\n[MIRROR_ASSY] Hai điểm trùng nhau.\n"));
    }

    [Fact]
    public void MessagesPreserveFileNamesAndRuntimeValues()
    {
        const string fileName = @"D:\Bản vẽ\Bracket 2.dxf";
        Assert.Equal($"! Could not write file: {fileName}",
            EnglishPresentation.Text($"! Không ghi được file: {fileName}"));
        Assert.Equal(fileName, EnglishPresentation.Text(fileName));
        Assert.Equal("- Height: 42.5 mm", EnglishPresentation.Text("- Chiều cao: 42.5 mm"));
    }

    [Fact]
    public void RequestedVietnameseSettingKeepsEnglishDialogResourcesOnMyCad()
    {
        string? title = null;
        string? language = null;
        var thread = new Thread(() =>
        {
            var application = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            LocalizationService.SetLanguage("vi");
            language = LocalizationService.CurrentLanguage;
            title = new UiStringExtension("DialogComponentParameters").ProvideValue(null!) as string;
            application.Shutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        Assert.Equal("en", language);
        Assert.Equal("Component Parameters", title);
    }
}
#endif
