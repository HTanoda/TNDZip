using System.Diagnostics;

namespace TndZip.Core.Tests;

public class TempFolderTests
{
    [Fact]
    public async Task TempFolder_Delete_DoesNotTouchJunctionTarget()
    {
        using var dir = new TempDir();
        var outside = dir.File("outside");
        Directory.CreateDirectory(outside);
        var keep = Path.Combine(outside, "keep.txt");
        File.WriteAllText(keep, "架空");
        File.SetAttributes(keep, FileAttributes.ReadOnly);

        var tmp = dir.File("tmp");
        Directory.CreateDirectory(tmp);
        var link = Path.Combine(tmp, "link");
        try
        {
            var psi = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add("mklink");
            psi.ArgumentList.Add("/J");
            psi.ArgumentList.Add(link);
            psi.ArgumentList.Add(outside);
            using (var p = Process.Start(psi)!)
            {
                var text = await p.StandardOutput.ReadToEndAsync() + await p.StandardError.ReadToEndAsync();
                await p.WaitForExitAsync();
                Assert.True(p.ExitCode == 0, "ジャンクションを作れませんでした (この環境ではテストできません): " + text);
            }

            var deleted = await TempFolder.DeleteAsync(tmp);

            Assert.True(deleted);
            Assert.True(File.Exists(keep));
            Assert.True(File.GetAttributes(keep).HasFlag(FileAttributes.ReadOnly));
        }
        finally
        {
            // Remove the link itself first, so that nothing below follows it into the outside folder.
            try { Directory.Delete(link); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            try { File.SetAttributes(keep, FileAttributes.Normal); } catch (IOException) { }
        }
    }
}
