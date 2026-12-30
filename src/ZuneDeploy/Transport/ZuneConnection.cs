using NativeGen;
using System.Security.Cryptography;
using ZuneDeploy.Transport.Mtpz;
using ZuneDeploy.Transport.Ptp;
using ZuneDeploy.Transport.Usb;

namespace ZuneDeploy.Transport;

/// <summary>
/// Connection to Zune with XNA session
/// </summary>
internal sealed class ZuneConnection {
    private readonly ITransport _transport;
    private readonly PtpSession _ptp;
    private DeviceInfo? _deviceInfo;
    private bool _trustedApp;

    private ZuneConnection(ITransport transport) {
        _transport = transport;
        _ptp = new PtpSession(transport);
    }

    public byte DeviceFamily { get; private set; }

    public static Result Open(out ZuneConnection? connection) {
        const ushort ZuneVendorId = 0x045E;
        const ushort ZuneHDProductId = 0x063E;
        const ushort ZuneSDProductId = 0x0710;

        connection = null;
        var result = OpenTransport(ZuneVendorId, ZuneHDProductId, out var transport);
        if (result == Result.ErrorNoDevice) {
            result = OpenTransport(ZuneVendorId, ZuneSDProductId, out transport);
        }
        if (result != Result.Ok) {
            return result;
        }

        var zune = new ZuneConnection(transport!);
        try {
            result = zune.Connect();
        } catch {
            result = Result.ErrorConnectionFailed;
        }

        if (result != Result.Ok) {
            zune.Close();
            return result;
        }
        connection = zune;
        return Result.Ok;
    }

    private static Result OpenTransport(ushort vendorId, ushort productId, out ITransport? transport) {
        if (OperatingSystem.IsWindows()) {
            var result = WinUsbTransport.Open(vendorId, productId, out var winUsb);
            transport = winUsb;
            return result;
        } else {
            var result = AftlTransport.Open(vendorId, productId, out var aftl);
            transport = aftl;
            return result;
        }
    }

    private Result Connect() {
        const uint DeviceIdentification = 0xD21A;

        _ptp.TryRunTransaction(PtpOperation.OpenSession, 1);

        if (!_ptp.TryRunTransaction(PtpOperation.GetDeviceInfo, [], null, out var deviceInfo)) {
            return Result.ErrorConnectionFailed;
        }
        _deviceInfo = DeviceInfo.Parse(deviceInfo!);

        _ptp.TryRunTransaction(PtpOperation.GetDevicePropValue, [DeviceIdentification], null, out var identification);
        DeviceFamily = identification![3];

        // Fail if session not authenticated
        if (_ptp.TryRunTransaction(PtpOperation.XNAOpenSession)) {
            return Result.Ok;
        }
        return Authenticate();
    }

    private Result Authenticate() {
        const ushort SessionInitiatorVersionInfo = 0xd406;
        const uint ZuneStorageId = 0x10001;

        PtpOperation[] mtpzOperations = [
            PtpOperation.SendWMDRMPDAppRequest,
            PtpOperation.GetWMDRMPDAppResponse,
            PtpOperation.EnableTrustedFilesOperations,
            PtpOperation.DisableTrustedFilesOperations,
            PtpOperation.EndTrustedAppSession,
        ];
        var keyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".mtpz-data");
        if (!File.Exists(keyPath)) {
            keyPath = ".mtpz-data";
        }
        if (!mtpzOperations.All(_deviceInfo!.Operations.Contains) || !File.Exists(keyPath)) {
            return Result.ErrorHandshakeFailed;
        }
        var keys = new MtpzKeys(keyPath);

        if (_deviceInfo.DeviceProperties.Contains(SessionInitiatorVersionInfo)) {
            const string initiator = "zune-deploy - MTPZClassDriver";
            var value = new byte[1 + (initiator.Length + 1) * 2];
            value[0] = (byte)(initiator.Length + 1);
            System.Text.Encoding.Unicode.GetBytes(initiator, 0, initiator.Length, value, 1);
            _ptp.TryRunTransaction(PtpOperation.SetDevicePropValue, [SessionInitiatorVersionInfo], value, out _);
        }

        _ptp.TryRunTransaction(PtpOperation.EndTrustedAppSession);
        _trustedApp = true;

        var challenge = RandomNumberGenerator.GetBytes(16);
        var certificateMessage = keys.GenerateCertificateMessage(challenge);
        if (!_ptp.TryRunTransaction(PtpOperation.SendWMDRMPDAppRequest, [], certificateMessage, out _)) {
            return Result.ErrorHandshakeFailed;
        }
        if (!_ptp.TryRunTransaction(PtpOperation.GetWMDRMPDAppResponse, [], null, out var response)) {
            return Result.ErrorHandshakeFailed;
        }
        var cmacKey = keys.VerifyResponse(response!, challenge);
        if (!_ptp.TryRunTransaction(PtpOperation.SendWMDRMPDAppRequest, [], MtpzKeys.SignResponse(cmacKey), out _)) {
            return Result.ErrorHandshakeFailed;
        }

        _ptp.TryRunTransaction(PtpOperation.GetStorageInfo, ZuneStorageId);
        return _ptp.TryRunTransaction(PtpOperation.XNAOpenSession, MtpzKeys.SignSessionRequest(cmacKey))
            ? Result.Ok
            : Result.ErrorHandshakeFailed;
    }

    public Result PollData(Span<byte> buffer, out int bytesRead) {
        bytesRead = 0;
        try {
            if (!_ptp.TryRunTransaction(PtpOperation.XNAReceiveData, [], null, out var data)) {
                return Result.ErrorReadFailed;
            }
            if (data == null) {
                return Result.Ok;
            }
            bytesRead = data.Length;
            if (buffer.Length < data.Length) {
                return Result.ErrorBufferTooSmall;
            }
            data.CopyTo(buffer);
            return Result.Ok;
        } catch {
            return Result.ErrorReadFailed;
        }
    }

    public Result SendData(ReadOnlySpan<byte> data) {
        try {
            return _ptp.TryRunTransaction(PtpOperation.XNASendData, [], data.ToArray(), out _) ? Result.Ok : Result.ErrorSendFailed;
        } catch {
            return Result.ErrorSendFailed;
        }
    }

    public void Close() {
        PtpOperation[] operations = _trustedApp
            ? [
                PtpOperation.XNACloseSession,
                PtpOperation.DisableTrustedFilesOperations,
                PtpOperation.EndTrustedAppSession,
                PtpOperation.CloseSession,
            ]
            : [PtpOperation.XNACloseSession, PtpOperation.CloseSession];
        foreach (var operation in operations) {
            try {
                _ptp.TryRunTransaction(operation);
            } catch {
                // Ignore I guess?
            }
        }
        _transport.Dispose();
    }
}
