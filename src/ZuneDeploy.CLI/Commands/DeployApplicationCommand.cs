using ZuneDeploy.Transport;
using ZuneDeploy.XNA.Channels;
using ZuneDeploy.XNA.Data;

namespace ZuneDeploy.CLI.Commands;

internal static class DeployApplicationCommand {
    public static async Task RunAsync(FileSystemInfo path, bool launch, bool printContainerInfo, bool deployRuntime, string? runtimeTokenOverride) {
        Zune? zune = null;

        try {
            var container = await Spinner.SpinForAsync($"Importing '{path.Name}'",
                () => Task.Run(() => path switch {
                    DirectoryInfo folder => ApplicationContainer.FromFolder(folder),
                    FileInfo file => ApplicationContainer.FromFile(file),
                    _ => throw new ContainerImportException($"'{path.Name}' is neither a file nor a folder")
                })
            );

            if (runtimeTokenOverride != null) {
                container.RuntimeToken = runtimeTokenOverride;
            }

            if (printContainerInfo) {
                Console.Write(container.ToString());
            }

            zune = await Spinner.SpinForAsync("Connecting to Zune",
                Zune.ConnectAsync,
                z => $"Connected to {z.DeviceFamily.AsWellKnownName()}"
            );


            if (!container.IsCompatible(zune.DeviceFamily)) {
                throw new Exception("Provided Application is not compatible with device");
            }


            if (deployRuntime) {
                await DeployRuntimeAsync(zune, container.RuntimeToken, printContainerInfo);
            }

            await DeployApplicationAsync(zune, container);

            if (launch) {
                await LaunchApplicationAsync(zune, container);
            }
        } catch (ContainerImportException e) {
            Spinner.Stop($"Failed to import application container: {e.Message}");
        } catch (Exception e) {
            Spinner.Stop($"Deploy Failed: {e.Message}", true);
        } finally {
            if (zune != null) {
                await zune.DisposeAsync();
            }
        }
    }

    private static async Task DeployRuntimeAsync(Zune zune, string runtimeToken, bool printContainerInfo) {
        RuntimeCollection collection = new();

        var container = collection.GetLatestContainerForToken(runtimeToken, zune.DeviceFamily)
            ?? throw new Exception($@"Failed to find runtime container '{runtimeToken}'.
Please deploy the runtime manually or provide the runtime at one of the following paths:
{String.Join("\n", collection.SearchPaths)}");

        if (printContainerInfo) {
            Console.Write(container.ToString());
        }

        await DeployRuntimeCommand.DeployRuntimeAsync(zune, container);
    }

    private static async Task DeployApplicationAsync(Zune zune, ApplicationContainer container) {
        Spinner.Start("Opening Deploy Channel");
        using GameDeployChannel deployChan = await zune.OpenXNAGameDeployChannelAsync();

        await Spinner.SpinForAsync("Opening App Container", async () => {
            await deployChan.OpenContainerAsync(container);
        });

        foreach (var file in container.Files) {
            await FileDeployUtil.DeployFileAsync(deployChan, file);
        }

        if (container.Thumbnail != null) {
            await FileDeployUtil.DeployThumbnailAsync(deployChan, container.Thumbnail);
        }

        await Spinner.SpinForAsync("Uploading Container Metadata", async () => {
            await deployChan.PutGamePropertiesExAsync(container);
        });
        await Spinner.SpinForAsync("Closing Game Container", deployChan.CloseGameContainerAsync);
    }

    private static async Task LaunchApplicationAsync(Zune zune, ApplicationContainer container) {
        using LaunchChannel launchChan = await zune.OpenXnaLaunchChannelAsync();
        await Spinner.SpinForAsync("Launching Application", async () => {
            await launchChan.LaunchInModeAsync(container.ContainerId, "", true);
        });
        await Spinner.SpinForAsync("Running", async () => {
            do {
                await Task.Delay(1000);
            } while (await launchChan.IsTitleRunningAsync());
        }, "Done");
    }
}
