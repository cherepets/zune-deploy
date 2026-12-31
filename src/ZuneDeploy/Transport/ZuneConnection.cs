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

    public static async Task<ZuneConnection> OpenAsync() {
        const ushort ZuneVendorId = 0x045E;
        const ushort ZuneHDProductId = 0x063E;
        const ushort ZuneSDProductId = 0x0710;

        ITransport transport;
        try {
            transport = await OpenTransportAsync(ZuneVendorId, ZuneHDProductId);
        } catch (TransportNoDeviceException) {
            transport = await OpenTransportAsync(ZuneVendorId, ZuneSDProductId);
        }

        var zune = new ZuneConnection(transport);
        try {
            await zune.ConnectAsync();
        } catch {
            await zune.CloseAsync();
            throw;
        }
        return zune;
    }

    private static async Task<ITransport> OpenTransportAsync(ushort vendorId, ushort productId) {
        if (OperatingSystem.IsBrowser()) {
            return await WebUsbTransport.OpenAsync(vendorId, productId);
        } else if (OperatingSystem.IsWindows()) {
            return WinUsbTransport.Open(vendorId, productId);
        } else {
            return AftlTransport.Open(vendorId, productId);
        }
    }

    private async Task ConnectAsync() {
        const uint DeviceIdentification = 0xD21A;

        await _ptp.RunTransactionAsync(PtpOperation.OpenSession, parameters: [1]);

        var (deviceInfoOk, deviceInfo) = await _ptp.RunTransactionAsync(PtpOperation.GetDeviceInfo);
        if (!deviceInfoOk) {
            throw new TransportConnectionFailedException();
        }
        _deviceInfo = DeviceInfo.Parse(deviceInfo);

        var (identificationOk, identification) = await _ptp.RunTransactionAsync(PtpOperation.GetDevicePropValue, parameters: [DeviceIdentification]);
        if (!identificationOk) {
            throw new TransportConnectionFailedException();
        }
        DeviceFamily = identification[3];

        // Fail if session not authenticated
        if ((await _ptp.RunTransactionAsync(PtpOperation.XNAOpenSession)).Ok) {
            return;
        }
        await AuthenticateAsync();
    }

    private async Task AuthenticateAsync() {
        const ushort SessionInitiatorVersionInfo = 0xd406;
        const uint ZuneStorageId = 0x10001;

        PtpOperation[] mtpzOperations = [
            PtpOperation.SendWMDRMPDAppRequest,
            PtpOperation.GetWMDRMPDAppResponse,
            PtpOperation.EnableTrustedFilesOperations,
            PtpOperation.DisableTrustedFilesOperations,
            PtpOperation.EndTrustedAppSession,
        ];
        if (!mtpzOperations.All(_deviceInfo!.Operations.Contains)) {
            throw new TransportHandshakeFailedException();
        }
        var keys = new ZuneMtpzKeys();

        if (_deviceInfo.DeviceProperties.Contains(SessionInitiatorVersionInfo)) {
            const string initiator = "zune-deploy - MTPZClassDriver";
            var value = new byte[1 + (initiator.Length + 1) * 2];
            value[0] = (byte)(initiator.Length + 1);
            System.Text.Encoding.Unicode.GetBytes(initiator, 0, initiator.Length, value, 1);
            await _ptp.RunTransactionAsync(PtpOperation.SetDevicePropValue, parameters: [SessionInitiatorVersionInfo], dataOut: value);
        }

        await _ptp.RunTransactionAsync(PtpOperation.EndTrustedAppSession);
        _trustedApp = true;

        var challenge = RandomNumberGenerator.GetBytes(16);
        var certificateMessage = keys.GenerateCertificateMessage(challenge);
        if (!(await _ptp.RunTransactionAsync(PtpOperation.SendWMDRMPDAppRequest, dataOut: certificateMessage)).Ok) {
            throw new TransportHandshakeFailedException();
        }

        var (getResponseOk, getResponse) = await _ptp.RunTransactionAsync(PtpOperation.GetWMDRMPDAppResponse);
        if (!getResponseOk) {
            throw new TransportHandshakeFailedException();
        }

        var cmacKey = keys.VerifyResponse(getResponse, challenge);
        var (setResponseOk, _) = await _ptp.RunTransactionAsync(PtpOperation.SendWMDRMPDAppRequest, dataOut: MtpzKeys.SignResponse(cmacKey));
        if (!setResponseOk) {
            throw new TransportHandshakeFailedException();
        }

        await _ptp.RunTransactionAsync(PtpOperation.GetStorageInfo, parameters: [ZuneStorageId]);
        if (!(await _ptp.RunTransactionAsync(PtpOperation.XNAOpenSession, parameters: MtpzKeys.SignSessionRequest(cmacKey))).Ok) {
            throw new TransportHandshakeFailedException();
        }
    }

    public async Task<int> PollDataAsync(byte[] buffer) {
        var response = await _ptp.RunTransactionAsync(PtpOperation.XNAReceiveData);
        if (!response.Ok) {
            throw new TransportReadFailedException();
        }
        if (response.Data.Length == 0) {
            return 0;
        }
        if (buffer.Length < response.Data.Length) {
            throw new TransportBufferTooSmallException();
        }
        response.Data.CopyTo(buffer, 0);
        return response.Data.Length;
    }

    public async Task SendDataAsync(byte[] data) {
        if (!(await _ptp.RunTransactionAsync(PtpOperation.XNASendData, dataOut: data)).Ok) {
            throw new TransportSendFailedException();
        }
    }

    public async Task CloseAsync() {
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
                await _ptp.RunTransactionAsync(operation);
            } catch {
                // Ignore I guess?
            }
        }
        _transport.Dispose();
    }
}
