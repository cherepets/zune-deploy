using System.Globalization;
using ZuneDeploy.Transport;
using ZuneDeploy.XNA.Protocol;

namespace ZuneDeploy.XNA.Channels;

public class LaunchChannel : Channel {
    private static readonly Guid _channelGuid = new("A40D216D-FBD3-40d4-B852-DE77478C1475");

    private LaunchChannel(Schema schema, ServiceStream stream) : base(schema, stream) { }

    public static async Task<LaunchChannel> OpenAsync(Client client) {
        var (schema, stream) = await ConnectAsync(client, _channelGuid);
        return new LaunchChannel(schema, stream);
    }

    /// <summary>
    /// Launch a title by its display name
    /// </summary>
    /// <param name="titleName">Name of title</param>
    /// <param name="cmdLn">Command Line Options</param>
    /// <param name="hostOptions">Host Options</param>
    /// <returns>???</returns>
    public Task<string> LaunchAsync(string titleName, string cmdLn, string hostOptions) {
        return InvokeAsync<string>("Launch", titleName, cmdLn, hostOptions);
    }

    /// <summary>
    /// Launch a title by its container id
    /// </summary>
    /// <param name="containerId">Id of container to launch</param>
    /// <param name="cmdLn">Command Line Options</param>
    /// <param name="hostOptions">Host Options</param>
    /// <returns></returns>
    public Task<string> LaunchAsync(Guid containerId, string cmdLn, string hostOptions) {
        return InvokeAsync<string>("LaunchTitle", containerId.ToString("N", CultureInfo.InvariantCulture), cmdLn, hostOptions);
    }

    /// <summary>
    /// Launch a title by its container id and optionally return to XNA mode when exiting application
    /// </summary>
    /// <param name="containerId">Id of container to launch</param>
    /// <param name="cmdLn">Command Line Options</param>
    /// <param name="returnToDevMode">Wheter to return to dev mode on exit</param>
    public Task LaunchInModeAsync(Guid containerId, string cmdLn, bool returnToDevMode) {
        return InvokeAsync("LaunchTestMode", containerId.ToString("N", CultureInfo.InvariantCulture), cmdLn, returnToDevMode);
    }

    /// <summary>
    /// Check if a title is currently running
    /// </summary>
    /// <returns>True if a title is currently running</returns>
    public Task<bool> IsTitleRunningAsync() {
        return InvokeAsync<bool>("IsTitleRunning");
    }

    /// <summary>
    /// Get the title name and executable name of the currently running title
    /// </summary>
    /// <returns>Title name and executable name</returns>
    public async Task<(string? titleName, string? executableName)> GetRunningTitleInfoAsync() {
        var response = await InvokeAsync<string>("GetRunningTitleInfo");
        var items = response.Split('|', StringSplitOptions.RemoveEmptyEntries);
        if (items.Length == 2) {
            return (items[0], items[1]);
        }

        return (null, null);
    }

    /// <summary>
    /// Get a list of available services
    /// </summary>
    /// <returns>List of available services</returns>
    public async Task<string[]> EnumerateAvailableServicesAsync() {
        var response = await InvokeAsync<string>("EnumerateAvailableServices");
        return response.Split('|', StringSplitOptions.RemoveEmptyEntries);
    }
}
