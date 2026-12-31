using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using ZuneDeploy.Transport;
using ZuneDeploy.XNA.Channels;
using ZuneDeploy.XNA.Data;

[assembly: SupportedOSPlatform("browser")]

namespace ZuneDeploy.Web;

public static partial class Wasm {
    [JSExport]
    internal static async Task Install(string fileName, byte[] appFile, string baseUrl) {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, Path.GetFileName(fileName));
        await File.WriteAllBytesAsync(path, appFile);
        var app = ApplicationContainer.FromFile(new FileInfo(path));
        Page.Log($"Imported '{fileName}'");

        using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

        Page.Log("Connecting to Zune");
        await using var zune = await Zune.ConnectAsync();
        Page.Log($"Connected to {zune.DeviceFamily.AsWellKnownName()}");

        if (!app.IsCompatible(zune.DeviceFamily)) {
            throw new Exception("Provided Application is not compatible with device");
        }

        await DeployApplication(zune, app);
        await LaunchApplication(zune, app);
    }

    private static async Task DeployApplication(Zune zune, ApplicationContainer app) {
        using var channel = await zune.OpenXNAGameDeployChannelAsync();
        await channel.OpenContainerAsync(app);
        Page.Log("Opened App Container");
        foreach (var file in app.Files) {
            await DeployFile(channel, file, content => channel.PutFileInContainerAsync(file.PathInContainer, content));
        }
        if (app.Thumbnail != null) {
            await DeployFile(channel, app.Thumbnail, channel.PutThumbnailInContainerAsync);
        }
        await channel.PutGamePropertiesExAsync(app);
        Page.Log("Uploaded Container Metadata");
        await channel.CloseGameContainerAsync();
        Page.Log("Closed Game Container");
    }

    private static async Task LaunchApplication(Zune zune, ApplicationContainer app) {
        using var channel = await zune.OpenXnaLaunchChannelAsync();
        await channel.LaunchInModeAsync(app.ContainerId, "", true);
        Page.Log("Launched Application");
        Page.Log("Running");
        do {
            await Task.Delay(1000);
        } while (await channel.IsTitleRunningAsync());
        Page.Log("Done");
    }

    private static async Task DeployFile(IFileDeployChannel channel, ContainerFile file, Func<Stream, Task> upload) {
        using var content = file.Open();
        long sent = 0;
        void OnBytesWritten(object? sender, ushort bytes) {
            sent += bytes;
            Page.Progress(file.PathInContainer, Math.Min(1.0, sent / (double)content.Length));
        }

        channel.OnBytesWritten += OnBytesWritten;
        try {
            await upload(content);
        } catch (Exception e) {
            Page.Log($"File Deploy Failed: {e.Message}");
            throw;
        } finally {
            channel.OnBytesWritten -= OnBytesWritten;
        }
        Page.Log($"Deployed {file.PathInContainer}");
    }

    private static partial class Page {
        [JSImport("log", "page")]
        public static partial void Log(string message);

        [JSImport("progress", "page")]
        public static partial void Progress(string file, double fraction);
    }
}
