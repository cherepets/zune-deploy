using ZuneDeploy.Transport;
using ZuneDeploy.XNA.Channels;
using ZuneDeploy.XNA.Protocol;

namespace ZuneDeploy;

public class Zune : IAsyncDisposable {
    private readonly Client _client;
    private bool _isConnected = false;

    public DeviceFamily DeviceFamily => _client.DeviceFamily;

    private Zune(Client client) {
        _client = client;
        _isConnected = true;
    }

    public static async Task<Zune> ConnectAsync() {
        return new Zune(await Client.ConnectAsync());
    }

    /// <summary>
    /// Opens a new <see cref="Channel"/> to the remote XNA Deploy Service.
    /// Use this channel to deploy files, games, applications to the Zune.
    /// </summary>
    /// <returns><see cref="GameDeployChannel"/></returns>
    public Task<GameDeployChannel> OpenXNAGameDeployChannelAsync() {
        return GameDeployChannel.OpenAsync(_client);
    }

    /// <summary>
    /// Opens a new <see cref="Channel"/> to the remote XNA Runtime Deploy Service.
    /// Use this to deploy xna / .net runtimes to a container.
    /// </summary>
    /// <returns><<see cref="RuntimeDeployChannel"/>/returns>
    public Task<RuntimeDeployChannel> OpenXNARuntimeDeployChannelAsync() {
        return RuntimeDeployChannel.OpenAsync(_client);
    }

    /// <summary>
    /// Opens a new <see cref="Channel"/> to the remote XNA Launch Service.
    /// Use this to launch a title / game / app.
    /// </summary>
    /// <returns><<see cref="LaunchChannel"/>/returns>
    public Task<LaunchChannel> OpenXnaLaunchChannelAsync() {
        return LaunchChannel.OpenAsync(_client);
    }

    /// <summary>
    /// Disconnects from the Zune.
    /// </summary>
    public async Task CloseAsync() {
        if (_isConnected) {
            await _client.CloseAsync();
            _isConnected = false;
        }
    }

    public async ValueTask DisposeAsync() {
        await CloseAsync();
        GC.SuppressFinalize(this);
    }
}
