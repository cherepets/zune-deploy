using ZuneDeploy.Transport;

namespace ZuneDeploy.XNA.Protocol;

internal class Response {
    public object Value { init; get; }
    public bool IsDataStreamRequest { init; get; }
    public ParameterType Type { init; get; }

    private Response(ParameterType type, object value, bool isDataStreamRequest) {
        Value = value;
        IsDataStreamRequest = isDataStreamRequest;
        Type = type;
    }

    public static async Task<T> ReadFromStreamAsync<T>(ServiceStream stream) {
        var response = await ReadFromStreamAsync(stream);
        return (T)response.Value;
    }

    public static async Task<Response> ReadFromStreamAsync(ServiceStream stream) {
        var reader = new AsyncBinaryReader(stream);
        await Message.ValidateHeaderAndTypeAsync(reader, MessageType.Response);

        bool isError = await reader.ReadBooleanAsync();
        bool isStreamReq = await reader.ReadBooleanAsync();

        if (isError) {
            int id = await reader.ReadInt32Async();
            string message = await reader.ReadStringAsync();
            throw new Exception($"XNA Error: {id} {message}");
        }

        object value;
        ParameterType type = (ParameterType)await reader.ReadByteAsync();
        switch (type) {
            case ParameterType.Byte:
                value = await reader.ReadByteAsync();
                break;
            case ParameterType.Boolean:
                value = await reader.ReadBooleanAsync();
                break;
            case ParameterType.Int16:
                value = await reader.ReadInt16Async();
                break;
            case ParameterType.Int32:
                value = await reader.ReadInt32Async();
                break;
            case ParameterType.Int64:
                value = await reader.ReadInt64Async();
                break;
            case ParameterType.Single:
                value = await reader.ReadSingleAsync();
                break;
            case ParameterType.Double:
                value = await reader.ReadDoubleAsync();
                break;
            case ParameterType.DateTime:
                value = new DateTime(await reader.ReadInt64Async());
                break;
            case ParameterType.String:
                value = await reader.ReadStringAsync();
                break;
            case ParameterType.Guid:
                value = new Guid(await reader.ReadBytesAsync(16));
                break;
            case ParameterType.Stream:
                throw new InvalidDataException("Stream cannot be parsed as a response");
            default:
                throw new InvalidDataException($"Invalid Parameter Type: {type}");
        }

        return new Response(type, value, isStreamReq);
    }
}
