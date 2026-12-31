using System.Collections.Concurrent;
using ZuneDeploy.Util;

namespace ZuneDeploy.Transport;

/// <summary>
/// Handles transport layer communication with the Zune, handshake, polling, etc.
/// Batches multiple Packets and Messages into a Packet, parses incoming packets into message and commands.
/// </summary>
public class Client {
    private ZuneConnection? _connection;
    private Task _connectionTask = Task.CompletedTask;
    private readonly StreamCollection _streamCollection;
    private readonly PacketReader _packetReader;
    private readonly PacketWriter _packetWriter;

    private readonly ConcurrentQueue<IWorkItem> _requests = [];
    private readonly Dictionary<byte, IWorkItem> _pendingRequests = [];
    private volatile Exception? _connectionError;

    public DeviceFamily DeviceFamily { private set; get; }

    private Client() {
        _streamCollection = new StreamCollection();
        _packetReader = new PacketReader(_streamCollection);
        _packetWriter = new PacketWriter(_streamCollection);

        _packetReader.OnStreamClosed += OnStreamClosed;
        _packetReader.OnStreamOpened += OnStreamOpened;
        _packetReader.OnAckCancel += OnAckCancel;
        _packetReader.OnRequestRefused += OnRequestRefused;
        _packetReader.OnAckDisconnect += OnAckDisconnect;
        _packetReader.OnHostRebooting += OnHostRebooting;
        _packetReader.OnKeepAlive += OnKeepAlive;
        _packetReader.OnDataProcessed += OnDataProcessed;
        _packetReader.OnClientError += OnClientError;
    }

    // Send close connection request and wait till it's closed.
    public async Task CloseAsync() {
        _requests.Enqueue(new CloseConnectionRequest());
        await _connectionTask;
    }

    /// <summary>
    /// Open a new stream to a known service.
    /// See <see cref="Service"/> for available services.
    /// </summary>
    /// <param name="serviceId">The name of the service to request</param>
    /// <returns><see cref="ServiceStream"/> to the requested service</returns>
    public async Task<ServiceStream> ConnectToServiceAsync(string serviceId) {
        var request = new OpenStreamRequest { ServiceId = serviceId };
        _requests.Enqueue(request);
        if (_connectionError != null) {
            request.Response.TrySetException(_connectionError);
        }
        // TODO: Implement canceling the request on timeout?
        return await request.Response.Task;
    }

    /// <summary>
    /// Close a stream.
    /// </summary>
    ///<remarks>
    /// The Zune will block any other open requests to the same id
    /// until we also send a close command to the Zune. The stream is
    /// only closed if both parties send a <see cref="CommandType.CloseStream">
    /// </remarks>
    /// <param name="streamId">The id of a stream to close</param>
    public void CloseStream(byte streamId) {
        _requests.Enqueue(new CloseStreamRequest { StreamId = streamId });
    }

    public static async Task<Client> ConnectAsync() {
        var client = new Client();
        var open = new OpenConnectionRequest();
        client._requests.Enqueue(open);
        client._connectionTask = Task.Run(client.RunAsync);
        await open.Response.Task;
        return client;
    }

    /// <summary>
    /// The <see cref="StreamClosedCommand"/> is sent by the Zune when it wants to close a stream
    /// or as an acknowledgment that a stream was closed when we requested to close it.
    /// </summary>
    private void OnStreamClosed(object? sender, StreamClosedCommand info) {
        //Console.WriteLine($"StreamClosed id={info.StreamId}");
        _streamCollection.CloseStream(info.StreamId);
    }

    /// <summary>
    /// The <see cref="StreamOpenedCommand"/> is sent by the Zune in response to a <see cref="OpenStreamCommand"/>
    /// in order to acknowledge that a stream was successfully opened.
    ///
    /// We have to acknowledge the open with a <see cref="AckOpenCommand"/>.
    /// </summary>
    private void OnStreamOpened(object? sender, StreamOpenedCommand info) {
        //Console.WriteLine($"StreamOpened id={info.StreamId} buffer={info.BufferSize}");
        _streamCollection.OnStreamOpened(info.StreamId, info.BufferSize);
        _packetWriter.SendCommand(new AckOpenCommand(info.StreamId));

        var reqeust = _pendingRequests[info.StreamId];
        if (reqeust is OpenStreamRequest request && reqeust != null) {
            request.Response.SetResult(_streamCollection.GetStream(info.StreamId));
            _pendingRequests.Remove(info.StreamId);
        }
    }

    /// <summary>
    /// Sent by the Zune when we try to open a stream to a service that does not exist
    /// </summary>
    private void OnRequestRefused(object? sender, RequestRefusedCommand info) {
        //Console.WriteLine($"RequestRefused id={info.StreamId}");
        // TODO: Close actual stream as well
        var reqeust = _pendingRequests[info.StreamId];
        if (reqeust is OpenStreamRequest request && reqeust != null) {
            request.Response.SetException(new Exception($"Failed to open stream id={info.StreamId}"));
            _pendingRequests.Remove(info.StreamId);
        }
    }

    private void OnAckCancel(object? sender, AckCancelCommand info) {
        //Console.WriteLine($"AckCancel id={info.StreamId}");
    }

    private void OnAckDisconnect(object? sender, AckDisconnectCommand info) {
        // AFAIK the Zune will not send this, instead it will close the connection instantly
        //Console.WriteLine($"AckDisconnect arg={info.Arg}");
    }

    private void OnHostRebooting(object? sender, RebootingCommand info) {
        //Console.WriteLine($"HostRebooting arg={info.Flags}");
    }

    private void OnKeepAlive(object? sender, KeepAliveCommand info) {
        //Console.WriteLine($"KeepAlive arg={info.Flags}");
    }

    private void OnDataProcessed(object? sender, DataProcessedCommand info) {
        //Console.WriteLine($"DataProcessed id={info.StreamId} consumed={info.BytesConsumed}");
        _streamCollection.OnDataProcessed(info.StreamId, info.BytesConsumed);
    }

    private void OnClientError(object? sender, ClientErrorCommand err) {
        throw new Exception("Client Error");
    }


    private async Task OpenConnectionAndShakeHandsAsync() {
        _connection = await ZuneConnection.OpenAsync();
        DeviceFamily = DeviceFamily.FromByte(_connection.DeviceFamily);

        byte[] firstPacket = new byte[Packet.PACKET_LENGTH];
        while (true) {
            try {
                if (await _connection.PollDataAsync(firstPacket) > 0) {
                    break;
                }
            } catch {
                // The Zune is not ready yet
            }
            await Task.Delay(1000);
        }

        if (!firstPacket.AsSpan().StartsWith("XX\0\u0001"u8)) {
            HexDump.Dump(firstPacket);
            throw new TransportHandshakeFailedException();
        }

        await _connection.SendDataAsync(HelloMessage.CreateMessage());
    }

    private async Task<bool> ProcessWorkItemsAsync() {
        bool shouldContinueRunning = true;

        while (_requests.TryDequeue(out IWorkItem? item)) {
            switch (item) {
                case OpenStreamRequest req:
                    ServiceStream stream = _streamCollection.CreateStream(CloseStream);
                    _packetWriter.SendCommand(new OpenStreamCommand(stream.StreamId, req.ServiceId));
                    _pendingRequests.Add(stream.StreamId, req);
                    break;
                case CloseStreamRequest req:
                    _streamCollection.CloseStream(req.StreamId);
                    _packetWriter.SendCommand(new CloseStreamCommand(req.StreamId));
                    break;
                case OpenConnectionRequest req:
                    try {
                        await OpenConnectionAndShakeHandsAsync();
                        req.Response.SetResult();
                    } catch (Exception e) {
                        req.Response.SetException(e);
                        shouldContinueRunning = false;
                    }
                    break;
                case CloseConnectionRequest req:
                    _packetWriter.SendCommand(new DisconnectCommand());
                    shouldContinueRunning = false;
                    break;
                default:
                    throw new Exception("Unknown Request");
            }
        }

        return shouldContinueRunning;
    }

    private async Task RunAsync() {
        try {
            await PollAndSendDataAsync();
        } catch (Exception e) {
            _connectionError = e;
            foreach (var request in _pendingRequests.Values.Concat(_requests).OfType<OpenStreamRequest>()) {
                request.Response.TrySetException(e);
            }
            _streamCollection.Abort(e);
        } finally {
            if (_connection != null) {
                // Give the Zune some time
                await Task.Delay(500);
                await _connection.CloseAsync();
            }
        }
    }

    private async Task PollAndSendDataAsync() {
        byte[] incomingPacket = new byte[Packet.PACKET_LENGTH];

        // If the initial connection fails, do not retry
        if (!await ProcessWorkItemsAsync()) { return; }

        bool shouldRun = true;
        while (shouldRun) {
            shouldRun = await ProcessWorkItemsAsync();

            try {
                if (_packetWriter.GetNextPacket(out byte[]? outgoingPacket)) {
                    if (outgoingPacket == null) {
                        throw new Exception("Packet was null");
                    }

                    await _connection!.SendDataAsync(outgoingPacket);
                }

                int read = await _connection!.PollDataAsync(incomingPacket);
                if (read > 0) {
                    _packetReader.ParseAndDispatch(incomingPacket);
                } else {
                    // The original driver waits 50ms when the Zune has nothing to send.
                    // It might be better to switch to two separate loops for sending and receiving.
                    // However, the Zune does not like it if we send data too quick, so we have to throttle it anyways.
                    // TODO: On MTP Error Code 0xa22a, increase the timeout to give the Zune some time to crunch the data.
                    await Task.Delay(1);
                }
            } catch when (!shouldRun) {
                // The Zune reboots after the disconnect, so the last transfer can fail
                break;
            }
        }
    }
}
