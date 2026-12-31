using System.Runtime.InteropServices;
using NativeGen;

namespace ZuneDeploy.Transport.Usb;

/// <summary>
/// Android File Transfer for Linux USB transport
/// </summary>
internal sealed partial class AftlTransport : ITransport {
    private readonly IntPtr _handle;

    private AftlTransport(IntPtr handle) {
        _handle = handle;
    }

    public static AftlTransport Open(ushort vendorId, ushort productId) {
        var result = (Result)OpenTransport(vendorId, productId, out IntPtr handle);
        if (result != Result.Ok) {
            throw ToException(result);
        }
        return new AftlTransport(handle);
    }

    private static TransportException ToException(Result result) {
        return result switch {
            Result.ErrorNoDevice => new TransportNoDeviceException(),
            Result.ErrorHandshakeFailed => new TransportHandshakeFailedException(),
            Result.ErrorBufferTooSmall => new TransportBufferTooSmallException(),
            Result.ErrorConnectionFailed => new TransportConnectionFailedException(),
            Result.ErrorReadFailed => new TransportReadFailedException(),
            Result.ErrorSendFailed => new TransportSendFailedException(),
            Result.ErrorAccessDenied => new TransportAccessDeniedException(),
            Result.ErrorDeviceBusy => new TransportDeviceBusyException(),
            _ => new TransportException($"Unknown error ({(int)result})"),
        };
    }

    public Task WriteAsync(ReadOnlyMemory<byte> data, int timeoutMs) {
        Write(data.Span, timeoutMs);
        return Task.CompletedTask;
    }

    public Task<int> ReadAsync(Memory<byte> buffer, int timeoutMs) {
        return Task.FromResult(Read(buffer.Span, timeoutMs));
    }

    private unsafe void Write(ReadOnlySpan<byte> data, int timeoutMs) {
        fixed (byte* p = data) {
            var result = (Result)TransportWrite(_handle, p, (nuint)data.Length, timeoutMs);
            if (result != Result.Ok) {
                throw ToException(result);
            }
        }
    }

    private unsafe int Read(Span<byte> buffer, int timeoutMs) {
        fixed (byte* p = buffer) {
            var result = (Result)TransportRead(_handle, p, (nuint)buffer.Length, out nuint read, timeoutMs);
            if (result != Result.Ok) {
                throw ToException(result);
            }
            return (int)read;
        }
    }

    public void Dispose() {
        CloseTransport(_handle);
    }

    [LibraryImport("zune-deploy-native")]
    private static partial int OpenTransport(ushort vendorId, ushort productId, out IntPtr transport);

    [LibraryImport("zune-deploy-native")]
    private static partial void CloseTransport(IntPtr transport);

    [LibraryImport("zune-deploy-native")]
    private static unsafe partial int TransportWrite(IntPtr transport, byte* buffer, nuint size, int timeoutMs);

    [LibraryImport("zune-deploy-native")]
    private static unsafe partial int TransportRead(IntPtr transport, byte* buffer, nuint size, out nuint bytesRead, int timeoutMs);
}
