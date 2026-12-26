using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace ZuneDeploy.Util;

internal static class CabArchive {
    public static Dictionary<string, byte[]> Read(byte[] cab) {
        try {
            int filesOffset = Int32(cab, 16);
            ushort folderCount = UInt16(cab, 26);
            ushort fileCount = UInt16(cab, 28);
            ushort flags = UInt16(cab, 30);

            int position = 36;
            int folderReserve = 0, blockReserve = 0;
            if ((flags & 4) != 0) { // has reserved fields
                folderReserve = cab[position + 2];
                blockReserve = cab[position + 3];
                position += 4 + UInt16(cab, position);
            }

            var folders = new byte[folderCount][];
            for (int i = 0; i < folderCount; i++) {
                folders[i] = ReadFolder(cab, Int32(cab, position), UInt16(cab, position + 4), UInt16(cab, position + 6), blockReserve);
                position += 8 + folderReserve;
            }

            var files = new Dictionary<string, byte[]>();
            position = filesOffset;
            for (int i = 0; i < fileCount; i++) {
                int size = Int32(cab, position);
                int offset = Int32(cab, position + 4);
                ushort folder = UInt16(cab, position + 8);
                position += 16;
                int nameLength = cab.AsSpan(position).IndexOf((byte)0);
                var name = Encoding.UTF8.GetString(cab, position, nameLength);
                position += nameLength + 1;
                files[name] = folders[folder].AsSpan(offset, size).ToArray();
            }
            return files;
        } catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or OverflowException) {
            throw new InvalidDataException("The cab is damaged", e);
        }
    }

    private static byte[] ReadFolder(byte[] cab, int position, ushort blockCount, ushort compression, int blockReserve) {
        bool isZip = (compression & 0xF) == 1;

        var folder = new MemoryStream();
        byte[] previous = [];
        for (int i = 0; i < blockCount; i++) {
            ushort compressedSize = UInt16(cab, position + 4);
            ushort size = UInt16(cab, position + 6);
            position += 8 + blockReserve;
            var data = cab.AsSpan(position, compressedSize);
            position += compressedSize;

            var block = isZip ? Inflate(data, size, previous) : data.ToArray();
            folder.Write(block);
            previous = block;
        }
        return folder.ToArray();
    }

    private static byte[] Inflate(ReadOnlySpan<byte> data, ushort size, byte[] previous) {
        var input = new MemoryStream();
        var header = new byte[5];
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(1), (ushort)previous.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(3), (ushort)~previous.Length);
        input.Write(header);
        input.Write(previous);
        input.Write(data[2..]);
        input.Position = 0;

        using var inflate = new DeflateStream(input, CompressionMode.Decompress);
        var output = new byte[previous.Length + size];
        int read = inflate.ReadAtLeast(output, output.Length, throwOnEndOfStream: false);
        return output[previous.Length..Math.Max(read, previous.Length)];
    }

    private static int Int32(byte[] data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
    private static ushort UInt16(byte[] data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
}
