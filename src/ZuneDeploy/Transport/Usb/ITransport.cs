namespace ZuneDeploy.Transport.Usb;

/// <summary>
/// USB transport
/// </summary>
internal interface ITransport : IDisposable {
    /// <summary>
    /// Sends data
    /// </summary>
    Task WriteAsync(ReadOnlyMemory<byte> data, int timeoutMs);

    /// <summary>
    /// Receive data
    /// </summary>
    Task<int> ReadAsync(Memory<byte> buffer, int timeoutMs);
}
