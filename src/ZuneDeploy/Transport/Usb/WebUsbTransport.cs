using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace ZuneDeploy.Transport.Usb;

/// <summary>
/// WebUSB transport (browser only)
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed partial class WebUsbTransport : ITransport {
    private readonly JSObject _device;

    private WebUsbTransport(JSObject device) {
        _device = device;
    }

    public static async Task<ITransport> OpenAsync(ushort vendorId, ushort productId) {
        var device = await WebUsb.Open(vendorId, productId) 
            ?? throw new TransportNoDeviceException();
        return new WebUsbTransport(device);
    }

    public async Task WriteAsync(ReadOnlyMemory<byte> data, int timeoutMs) {
        await WebUsb.Write(_device, data.ToArray(), timeoutMs);
    }

    public async Task<int> ReadAsync(Memory<byte> buffer, int timeoutMs) {
        await WebUsb.Read(_device, buffer.Length, timeoutMs);
        var data = _device.GetPropertyAsByteArray("data")!;
        data.CopyTo(buffer);
        return data.Length;
    }

    public void Dispose() {
        WebUsb.Close(_device);
        _device.Dispose();
    }

    private static partial class WebUsb {
        [JSImport("open", "webusb")]
        public static partial Task<JSObject?> Open(int vendorId, int productId);

        [JSImport("write", "webusb")]
        public static partial Task Write(JSObject device, byte[] data, int timeoutMs);

        [JSImport("read", "webusb")]
        public static partial Task Read(JSObject device, int length, int timeoutMs);

        [JSImport("close", "webusb")]
        public static partial void Close(JSObject device);
    }
}
