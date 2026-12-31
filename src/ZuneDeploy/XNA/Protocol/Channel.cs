using ZuneDeploy.Transport;

namespace ZuneDeploy.XNA.Protocol;


public abstract class Channel : IDisposable {

    private static readonly RemoteProcedure _createChannel = new(
        "CreateChannel",
        [new Parameter("ChannelId", ParameterType.Guid)]
    );

    private readonly Schema _schema;
    private readonly ServiceStream _stream;

    private bool _disposed = false;

    public event EventHandler<ushort>? OnBytesWritten;

    internal Channel(Schema schema, ServiceStream stream) {
        _schema = schema;
        _stream = stream;

        _stream.OnBytesWritten += (_, bytes) => {
            OnBytesWritten?.Invoke(null, bytes);
        };
    }

    internal static async Task<(Schema, ServiceStream)> ConnectAsync(Client client, Guid channelId) {
        int serviceIdTag = -1;

        using (ServiceStream brokerStream = await client.ConnectToServiceAsync(Service.ChannelBroker)) {
            Request.WriteToStream(brokerStream, _createChannel, channelId);
            serviceIdTag = await Response.ReadFromStreamAsync<int>(brokerStream);
        }

        string serviceId = Service.XnaChannel(serviceIdTag);
        var stream = await client.ConnectToServiceAsync(serviceId);
        var schema = await Schema.ReadFromStreamAsync(stream);
        return (schema, stream);
    }

    public override string ToString() {
        return _schema.ToString();
    }

    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _stream.Dispose();
        GC.SuppressFinalize(this);
    }

    ~Channel() {
        Dispose();
    }

    protected async Task<T> InvokeAsync<T>(string name, params object[] arguments) {
        return (T)await InvokeAsync(name, arguments);
    }

    protected async Task<object> InvokeAsync(string name, params object[] arguments) {
        ArgumentNullException.ThrowIfNull(arguments);
        RemoteProcedure definition = _schema.GetDefinition(name);

        if (arguments.Length != definition.Parameters.Count) {
            throw new ArgumentException($"Invalid number of argumnets for '{name}'", "arguments");
        }

        Request.WriteToStream(_stream, definition, arguments);
        var response = await Response.ReadFromStreamAsync(_stream);
        while (response.IsDataStreamRequest) {
            int id = Convert.ToUInt16(response.Value) - 1;

            var stream = arguments[id];
            if (stream is not Stream) {
                throw new Exception($"Parameter at index id={id} is not a stream");
            }

            Request.WriteDataStreamToStream(_stream, (Stream)stream);
            response = await Response.ReadFromStreamAsync(_stream);
        }

        return response.Value;
    }
}
