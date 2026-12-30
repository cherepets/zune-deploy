namespace ZuneDeploy.Transport.Ptp {
    internal enum PtpOperation : ushort {
        GetDeviceInfo = 0x1001,
        OpenSession = 0x1002,
        CloseSession = 0x1003,
        GetStorageIDs = 0x1004,
        GetStorageInfo = 0x1005,
        GetDevicePropValue = 0x1015,
        SetDevicePropValue = 0x1016,

        SendWMDRMPDAppRequest = 0x9212,
        GetWMDRMPDAppResponse = 0x9213,
        EnableTrustedFilesOperations = 0x9214,
        DisableTrustedFilesOperations = 0x9215,
        EndTrustedAppSession = 0x9216,

        XNAOpenSession = 0x9220,
        XNACloseSession = 0x9221,
        XNASendData = 0x9222,
        XNAReceiveData = 0x9223,
    }
}
