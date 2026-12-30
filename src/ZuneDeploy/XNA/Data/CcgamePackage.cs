using System.Formats.Nrbf;
using System.Resources;
using ZuneDeploy.Util;
using ZuneDeploy.XNA.Channels;

namespace ZuneDeploy.XNA.Data;

/// <summary>
/// Game package created by XNA Studio, a game software development kit used for making Windows, Xbox 360, and Windows Phone games;
/// includes all development assets (source code, resources, etc.) and incorporates digital protection
/// to make sure that the contents are protected from unwanted access.
/// 
/// It is a cabinet (.cab) file, so it can be opened by <see cref="CabArchive"/>
/// </summary>
internal sealed class CcgamePackage {
    /// <summary>
    /// Package ID
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>
    /// Package title
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// Package description
    /// </summary>
    public required string? Description { get; init; }

    /// <summary>
    /// Startup assembly file
    /// </summary>
    public required string StartupAssembly { get; init; }

    /// <summary>
    /// Runtime version, for example Zune.v4.0.Beta
    /// </summary>
    public required string RuntimeToken { get; init; }

    /// <summary>
    /// Thumbnail bitmap
    /// </summary>
    public required byte[]? Thumbnail { get; init; }

    /// <summary>
    /// Files found in the package
    /// </summary>
    public required List<ContainerFile> Files { get; init; }

    // All metadata is coming from this file
    private const string InfoFile = "XCabInfo.resources";

    /// <summary>
    /// Read .ccgame file and extract all metadata and read all files
    /// </summary>
    /// <param name="data">Bytes of a fully loaded .ccgame file</param>
    /// <returns><see cref="CcgamePackage"/> instance</returns>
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

    // Read metadata string
    private static string ReadString(ResourceReader info, string name) {
        info.GetResourceData(name, out var type, out var data);
        return type switch {
            "ResourceTypeCode.String" => new BinaryReader(new MemoryStream(data)).ReadString(),
            "ResourceTypeCode.Null" => "",
            _ => throw new InvalidDataException($"{name} is not a string"),
        };
    }

    // Deserialize .NET binary
    // <see href="https://learn.microsoft.com/en-us/dotnet/standard/serialization/binaryformatter-migration-guide/read-nrbf-payloads" />
    private static SerializationRecord ReadObject(ResourceReader info, string name) {
        info.GetResourceData(name, out _, out var data);
        // either ClassRecord or ArrayRecord
        return NrbfDecoder.Decode(new MemoryStream(data));
    }

    // Parse GUID
    private static Guid ReadGuid(ClassRecord guid) => new(
        guid.GetInt32("_a"), guid.GetInt16("_b"), guid.GetInt16("_c"),
        guid.GetByte("_d"), guid.GetByte("_e"), guid.GetByte("_f"), guid.GetByte("_g"),
        guid.GetByte("_h"), guid.GetByte("_i"), guid.GetByte("_j"), guid.GetByte("_k")
    );

    // Read thumbnail as bitmap
    private static byte[]? ReadThumbnail(ResourceReader info) {
        info.GetResourceData("GameThumbnail", out var type, out _);
        if (!type.StartsWith("System.Drawing.Bitmap")) {
            return null;
        }
        var bitmap = (ClassRecord)ReadObject(info, "GameThumbnail");
        return ((SZArrayRecord<byte>)bitmap.GetArrayRecord("Data")!).GetArray();
    }
}
