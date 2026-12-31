using System.Buffers.Binary;
using System.Text;

namespace ZuneDeploy.XNA.Protocol;

internal sealed class AsyncBinaryReader(Stream stream) {
    public async Task<byte[]> ReadBytesAsync(int count) {
        var buffer = new byte[count];
        await stream.ReadExactlyAsync(buffer);
        return buffer;
    }

    public async Task<byte> ReadByteAsync() => (await ReadBytesAsync(1))[0];
    public async Task<bool> ReadBooleanAsync() => await ReadByteAsync() != 0;
    public async Task<short> ReadInt16Async() => BinaryPrimitives.ReadInt16LittleEndian(await ReadBytesAsync(2));
    public async Task<int> ReadInt32Async() => BinaryPrimitives.ReadInt32LittleEndian(await ReadBytesAsync(4));
    public async Task<long> ReadInt64Async() => BinaryPrimitives.ReadInt64LittleEndian(await ReadBytesAsync(8));
    public async Task<float> ReadSingleAsync() => BinaryPrimitives.ReadSingleLittleEndian(await ReadBytesAsync(4));
    public async Task<double> ReadDoubleAsync() => BinaryPrimitives.ReadDoubleLittleEndian(await ReadBytesAsync(8));

    public async Task<string> ReadStringAsync() {
        int length = 0; // in bytes
        for (int shift = 0; ; shift += 7) {
            if (shift > 28) {
                throw new InvalidDataException("Cannot read string length");
            }
            byte b = await ReadByteAsync();
            length |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) {
                break;
            }
        }
        return Encoding.Unicode.GetString(await ReadBytesAsync(length));
    }
}
