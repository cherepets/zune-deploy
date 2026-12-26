using System.Formats.Nrbf;
using System.Resources;
using ZuneDeploy.Util;
using ZuneDeploy.XNA.Channels;

namespace ZuneDeploy.XNA.Data;

internal sealed class CcgamePackage {
    private const string InfoFile = "XCabInfo.resources";

    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required string? Description { get; init; }
    public required string StartupAssembly { get; init; }
    public required string RuntimeToken { get; init; }
    public required byte[]? Thumbnail { get; init; }
    public required List<ContainerFile> Files { get; init; }

    public static CcgamePackage Read(byte[] data) {
        try {
            var cabinet = CabArchive.Read(data);
            if (!cabinet.TryGetValue(InfoFile, out var infoFile)) {
                throw new InvalidDataException($"{InfoFile} is missing");
            }
            using var info = new ResourceReader(new MemoryStream(infoFile));

            var runtime = ReadString(info, "RuntimeProfile");
            var names = (string[,])((ArrayRecord)ReadObject(info, "Files")).GetArray(typeof(string[,]));
            var files = new List<ContainerFile>();
            for (int i = 0; i < names.GetLength(1); i++) {
                files.Add(ContainerFile.FromBytes(names[1, i], cabinet[names[0, i]]));
            }

            var startupAssembly = ReadString(info, "StartupAssembly");
            if (!files.Any(f => f.PathInContainer.Equals(startupAssembly, StringComparison.OrdinalIgnoreCase))) {
                throw new ContainerPathNotFoundException(startupAssembly, "StartupAssembly");
            }

            return new CcgamePackage {
                Id = ReadGuid((ClassRecord)ReadObject(info, "GameGuid")),
                Title = ReadString(info, "GameTitle"),
                Description = ReadString(info, "GameDescription"),
                StartupAssembly = startupAssembly,
                RuntimeToken = RuntimeDeployChannel.NormalizeRuntimeToken(runtime),
                Thumbnail = ReadThumbnail(info),
                Files = files,
            };
        } catch (Exception e) {
            throw new ContainerImportException($"Not a valid .ccgame file: {e.Message}");
        }
    }

    private static string ReadString(ResourceReader info, string name) {
        info.GetResourceData(name, out var type, out var data);
        return type switch {
            "ResourceTypeCode.String" => new BinaryReader(new MemoryStream(data)).ReadString(),
            "ResourceTypeCode.Null" => "",
            _ => throw new InvalidDataException($"{name} is not a string"),
        };
    }

    private static SerializationRecord ReadObject(ResourceReader info, string name) {
        info.GetResourceData(name, out _, out var data);
        // either ClassRecord or ArrayRecord
        return NrbfDecoder.Decode(new MemoryStream(data));
    }

    private static Guid ReadGuid(ClassRecord guid) => new(
        guid.GetInt32("_a"), guid.GetInt16("_b"), guid.GetInt16("_c"),
        guid.GetByte("_d"), guid.GetByte("_e"), guid.GetByte("_f"), guid.GetByte("_g"),
        guid.GetByte("_h"), guid.GetByte("_i"), guid.GetByte("_j"), guid.GetByte("_k")
    );

    private static byte[]? ReadThumbnail(ResourceReader info) {
        info.GetResourceData("GameThumbnail", out var type, out _);
        if (type == "ResourceTypeCode.Null") {
            return null;
        }
        var bitmap = (ClassRecord)ReadObject(info, "GameThumbnail");
        return ((SZArrayRecord<byte>)bitmap.GetArrayRecord("Data")!).GetArray();
    }
}
