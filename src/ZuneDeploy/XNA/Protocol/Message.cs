namespace ZuneDeploy.XNA.Protocol;

internal enum MessageType : byte {
    Schema = 0,
    Request = 1,
    Response = 2
}

internal abstract class Message {
    internal static readonly byte[] HeaderMagicValue = [0x58, 0x4e, 0x41, 0x46, 0x54, 0x57]; // XNAFTW

    internal static async Task ValidateHeaderAndTypeAsync(AsyncBinaryReader reader, MessageType expectedType) {
        byte[] magic = await reader.ReadBytesAsync(HeaderMagicValue.Length);
        if (!magic.SequenceEqual(HeaderMagicValue)) {
            throw new InvalidDataException("Magic header balue was incorrect");
        }

        MessageType type = (MessageType)await reader.ReadByteAsync();
        if (type != expectedType) {
            throw new InvalidDataException($"Expected message of type {expectedType} but got {type}");
        }
    }
}