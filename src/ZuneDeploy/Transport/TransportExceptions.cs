namespace ZuneDeploy.Transport;

public class TransportException(string reason) : IOException($"Communication error: {reason}") { }

public class TransportNoDeviceException() : TransportException("No device") { }
public class TransportAccessDeniedException() : TransportException("Access denied") { }
public class TransportDeviceBusyException() : TransportException("Device busy") { }
public class TransportHandshakeFailedException() : TransportException("Handshake failed") { }
public class TransportBufferTooSmallException() : TransportException("Buffer too small") { }
public class TransportConnectionFailedException() : TransportException("Connection failed") { }
public class TransportReadFailedException() : TransportException("Read failed") { }
public class TransportSendFailedException() : TransportException("Send failed") { }
