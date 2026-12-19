using ace_run.Services;
using Xunit;

namespace ace_run.Tests;

public class FileLocationTests
{
    // --- FolderOf ---

    [Fact]
    public void An_existing_folder_is_opened()
        => Assert.Equal(@"C:\Program Files\App",
            FileLocation.FolderOf(@"C:\Program Files\App\app.exe", _ => true));

    [Fact]
    public void A_folder_that_is_gone_is_not_opened()
        => Assert.Null(FileLocation.FolderOf(@"C:\Gone\app.exe", _ => false));

    [Fact]
    public void An_app_at_a_drive_root_opens_the_root()
        => Assert.Equal(@"C:\", FileLocation.FolderOf(@"C:\app.exe", _ => true));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("app.exe")]
    public void A_path_with_no_folder_opens_nothing(string? path)
        => Assert.Null(FileLocation.FolderOf(path, _ => true));

    // --- UsableManager ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_configured_means_Explorer(string? configured)
        => Assert.Null(FileLocation.UsableManager(configured, _ => true));

    [Fact]
    public void A_configured_manager_that_exists_is_used()
        => Assert.Equal(@"C:\Tools\fm.exe", FileLocation.UsableManager(@"C:\Tools\fm.exe", _ => true));

    [Fact]
    public void A_manager_that_was_uninstalled_falls_back_to_Explorer()
        => Assert.Null(FileLocation.UsableManager(@"C:\Tools\fm.exe", _ => false));

    [Fact]
    public void A_relative_path_is_not_resolved_against_the_current_directory()
    {
        var probed = false;
        Assert.Null(FileLocation.UsableManager("fm.exe", _ => probed = true));
        Assert.False(probed);
    }

    [Fact]
    public void Surrounding_whitespace_in_the_setting_is_ignored()
        => Assert.Equal(@"C:\Tools\fm.exe", FileLocation.UsableManager("  C:\\Tools\\fm.exe  ", _ => true));

    // --- Commands ---

    [Fact]
    public void Explorer_selects_the_file()
    {
        var psi = FileLocation.InExplorer(@"C:\Program Files\App\app.exe");

        Assert.Equal("explorer.exe", psi.FileName);
        Assert.Equal("/select,\"C:\\Program Files\\App\\app.exe\"", psi.Arguments);
        Assert.True(psi.UseShellExecute);
    }

    [Fact]
    public void A_manager_gets_the_folder_as_its_one_argument()
    {
        var psi = FileLocation.InManager(@"C:\Tools\fm.exe", @"C:\Program Files\App");

        Assert.Equal(@"C:\Tools\fm.exe", psi.FileName);
        Assert.Equal([@"C:\Program Files\App"], psi.ArgumentList);
        Assert.Equal(string.Empty, psi.Arguments);
        Assert.True(psi.UseShellExecute);
    }
}
