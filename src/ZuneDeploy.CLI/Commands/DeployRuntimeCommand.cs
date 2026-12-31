
using ZuneDeploy.Transport;
using ZuneDeploy.XNA.Channels;
using ZuneDeploy.XNA.Data;

namespace ZuneDeploy.CLI.Commands;

internal static class DeployRuntimeCommand {
    public static async Task RunAsync(DirectoryInfo folder, bool printContainerInfo) {
        Zune? zune = null;

        try {
            var container = await Spinner.SpinForAsync($"Importing Runtime Container '{folder.Name}'",
                () => Task.Run(() => RuntimeContainer.FromFolder(folder))
            );

            if (printContainerInfo) {
                Console.Write(container.ToString());
            }

            zune = await Spinner.SpinForAsync("Connecting to Zune",
                Zune.ConnectAsync,
                z => $"Connected to {z.DeviceFamily.AsWellKnownName()}"
            );

            await DeployRuntimeAsync(zune, container);
        } catch (ContainerImportException e) {
            Spinner.Stop($"Failed to import runtime container: {e.Message}");
        } catch (Exception e) {
            Spinner.Stop($"Deploy Failed: {e.Message}", true);
        } finally {
            if (zune != null) {
                await zune.DisposeAsync();
            }
        }
    }

    public static async Task DeployRuntimeAsync(Zune zune, RuntimeContainer runtimeContainer) {
        Spinner.Start("Checking if runtime is available");

        if (!runtimeContainer.IsCompatible(zune.DeviceFamily)) {
            throw new Exception("Provided Runtime Container is not compatible with device");
        }

        using RuntimeDeployChannel channel = await zune.OpenXNARuntimeDeployChannelAsync();

        if (await channel.IsRuntimeAvailableAsync(runtimeContainer)) {
            Spinner.Stop($"Runtime '{runtimeContainer.RuntimeToken}' version=0x{runtimeContainer.Version:X} is already available.");
            return;
        }
        Spinner.Stop($"Runtime '{runtimeContainer.RuntimeToken}' version=0x{runtimeContainer.Version:X} is not available and will be deployed now.");

        await Spinner.SpinForAsync("Opening Runtime Container", async () => {
            await channel.OpenRuntimeContainerAsync(runtimeContainer.RuntimeToken, runtimeContainer.Version);
        });

        foreach (var file in runtimeContainer.Files) {
            await FileDeployUtil.DeployFileAsync(channel, file);
        }

        await Spinner.SpinForAsync(
            "Closing Runtime Container",
            channel.CloseRuntimeContainerAsync,
            $"Deployed Runtime token='{runtimeContainer.RuntimeToken}' version={runtimeContainer.Version:X}"
        );
    }
}
