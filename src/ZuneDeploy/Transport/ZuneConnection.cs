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

        _ptp.RunTransaction(PtpOperation.OpenSession, parameters: [1]);

        var (deviceInfoOk, deviceInfo) = _ptp.RunTransaction(PtpOperation.GetDeviceInfo);
        if (!deviceInfoOk) {
            return Result.ErrorConnectionFailed;
        }
        _deviceInfo = DeviceInfo.Parse(deviceInfo);

        var (identificationOk, identification) = _ptp.RunTransaction(PtpOperation.GetDevicePropValue, parameters: [DeviceIdentification]);
        if (!identificationOk) {
            return Result.ErrorConnectionFailed;
        }
        DeviceFamily = identification[3];

        // Fail if session not authenticated
        if (_ptp.RunTransaction(PtpOperation.XNAOpenSession).Ok) {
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
            _ptp.RunTransaction(PtpOperation.SetDevicePropValue, parameters: [SessionInitiatorVersionInfo], dataOut: value);
        }

        _ptp.RunTransaction(PtpOperation.EndTrustedAppSession);
        _trustedApp = true;

        var challenge = RandomNumberGenerator.GetBytes(16);
        var certificateMessage = keys.GenerateCertificateMessage(challenge);
        if (!_ptp.RunTransaction(PtpOperation.SendWMDRMPDAppRequest, dataOut: certificateMessage).Ok) {
            return Result.ErrorHandshakeFailed;
        }

        var (getResponseOk, getResponse) = _ptp.RunTransaction(PtpOperation.GetWMDRMPDAppResponse);
        if (!getResponseOk) {
            return Result.ErrorHandshakeFailed;
        }

        var cmacKey = keys.VerifyResponse(getResponse, challenge);
        var (setResponseOk, _) = _ptp.RunTransaction(PtpOperation.SendWMDRMPDAppRequest, dataOut: MtpzKeys.SignResponse(cmacKey));
        if (!setResponseOk) {
            return Result.ErrorHandshakeFailed;
        }

        _ptp.RunTransaction(PtpOperation.GetStorageInfo, parameters: [ZuneStorageId]);
        return _ptp.RunTransaction(PtpOperation.XNAOpenSession, parameters: MtpzKeys.SignSessionRequest(cmacKey)).Ok
            ? Result.Ok
            : Result.ErrorHandshakeFailed;
    }

    public Result PollData(Span<byte> buffer, out int bytesRead) {
        bytesRead = 0;
        try {
            var response = _ptp.RunTransaction(PtpOperation.XNAReceiveData);
            if (!response.Ok) {
                return Result.ErrorReadFailed;
            }
            bytesRead = response.Data.Length;
            if (buffer.Length < response.Data.Length) {
                return Result.ErrorBufferTooSmall;
            }
            response.Data.CopyTo(buffer);
            return Result.Ok;
        } catch {
            return Result.ErrorReadFailed;
        }
    }

    public Result SendData(ReadOnlySpan<byte> data) {
        try {
            return _ptp.RunTransaction(PtpOperation.XNASendData, dataOut: data.ToArray()).Ok ? Result.Ok : Result.ErrorSendFailed;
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
                _ptp.RunTransaction(operation);
            } catch {
                // Ignore I guess?
            }
        }
        _transport.Dispose();
    }
}
