using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Text;
using ZuneDeploy.Transport;

namespace ZuneDeploy.XNA.Data;

public record DeployConfiguration {
    public required Guid ContainerId { init; get; }
    public required string DisplayName { init; get; }
    public required string? Description { init; get; }
    public required string EntryPoint { init; get; }
    public required string RuntimeToken { set; get; }
    public required string SourceFolderName { init; get; }
    public required string? ThumbnailFileName { init; get; }
    public required DeviceCompatibility Compatibility { init; get; }

    protected static readonly string DeployKitConfigName = "application.cfg";
    protected static readonly string ZuneDeployConfigName = "app.json";

    public static DeployConfiguration FromDeployKitConfiguration(string path) {
        return FromDeployKitConfiguration(File.ReadAllLines(path));
    }
    public static DeployConfiguration FromDeployKitConfiguration(string[] lines) {
        Dictionary<string, string> config = [];

        int lineNumber = 0;
        foreach (string rawLine in lines) {
            lineNumber++;
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) {
                continue;
            }

            string[] parts = line.Split(':', 2);
            if (parts.Length != 2) {
                throw new ParseConfigurationException("Line must contain exactly one key value pair: `key: value`", lineNumber);
            }

            string key = parts[0].Trim().ToLower();
            if (key.Length == 0) {
                throw new ParseConfigurationException("Key must not be empty", lineNumber);
            }

            string value = parts[1].Trim();
            if (value.Length == 0) {
                throw new ParseConfigurationException("Value must not be empty", lineNumber);
            }

            if (config.ContainsKey(key)) {
                throw new ParseConfigurationException($"Duplicate Keys. Key '{key}' was already set on a previous line.", lineNumber);
            }

            config[key] = value;
        }

        config.TryGetValue("thumbnail", out string? thumbnail);
        config.TryGetValue("description", out string? description);
        config.TryGetValue("compatibility", out string? rawCompatibility);


        return new DeployConfiguration() {
            ContainerId = Guid.Parse(config["guid"]),
            DisplayName = config["name"],
            Description = description,
            EntryPoint = config["exec"],
            RuntimeToken = RuntimeContainer.DefaultRuntimeToken,
            SourceFolderName = config["src"],
            ThumbnailFileName = thumbnail,
            Compatibility = ParseCompatibility(rawCompatibility)
        };
    }

    private static DeviceCompatibility ParseCompatibility(string? raw) {
        if (raw == null) {
            return DeviceCompatibility.ANY;
        }

        raw = raw.Trim().ToLower();

        return raw switch {
            "any" => DeviceCompatibility.ANY,
            "hd" => DeviceCompatibility.ZUNE_HD_ONLY,
            "sd" => DeviceCompatibility.ZUNE_SD_ONLY,
            _ => throw new InvalidValueException("compatibility", "Compatibility has to by one of { any, hd, sd }")
        };
    }

    protected static DeployConfiguration FromZuneDeployConfiguration(string path) {
        throw new NotImplementedException("Zune Deploy Config Files are not supported yet.");
    }
}

public record ApplicationContainer : DeployConfiguration {
    public required ReadOnlyCollection<ContainerFile> Files { init; get; }
    public required ContainerFile? Thumbnail { init; get; }

    [SetsRequiredMembers]
    private ApplicationContainer(DeployConfiguration _config, ReadOnlyCollection<ContainerFile> _files, ContainerFile? thumbnail) : base(_config) {
        Files = _files;
        Thumbnail = thumbnail;
    }

    public static ApplicationContainer FromFolder(DirectoryInfo folder) {
        DeployConfiguration config;

        string deployKitConfig = Path.Join(folder.FullName, DeployKitConfigName);
        string zuneDeployConfig = Path.Join(folder.FullName, ZuneDeployConfigName);

        if (Path.Exists(deployKitConfig)) {
            config = DeployConfiguration.FromDeployKitConfiguration(deployKitConfig);
        } else if (Path.Exists(zuneDeployConfig)) {
            config = DeployConfiguration.FromZuneDeployConfiguration(zuneDeployConfig);
        } else {
            throw new MissingConfigurationException(deployKitConfig);
        }

        // Check if Thumbnail exists
        ContainerFile? thumbnail = null;

        if (config.ThumbnailFileName != null) {
            string thumbnailPath = Path.Join(folder.FullName, config.ThumbnailFileName);
            if (!File.Exists(thumbnailPath)) {
                throw new ContainerPathNotFoundException(thumbnailPath, "thumbnail");
            }
            thumbnail = ContainerFile.FromDisk(folder.FullName, thumbnailPath);
        }

        // Check if entry point executable exists
        string execPath = Path.Join(folder.FullName, config.SourceFolderName, config.EntryPoint);
        if (!Path.Exists(execPath)) {
            throw new ContainerPathNotFoundException(execPath, "exec");
        }

        // Collect all files in src folder
        string sourcePath = Path.Join(folder.FullName, config.SourceFolderName);
        var files = ContainerFile.CollectFromFolder(sourcePath);

        return new ApplicationContainer(config, files.AsReadOnly(), thumbnail);
    }

    public static ApplicationContainer FromFile(FileInfo file) {
        return file.Extension.ToLowerInvariant() switch {
            ".ccgame" => FromCcgame(File.ReadAllBytes(file.FullName)),
            ".zip" => FromZip(File.ReadAllBytes(file.FullName)),
            _ => throw new ContainerImportException("The file is neither a .ccgame nor a .zip")
        };
    }

    private static ApplicationContainer FromZip(byte[] data) {
        string NormalizeZipPath(string path) {
            path = path.Replace('\\', '/');
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(part => part != ".").ToArray();
            return string.Join('/', parts) + (path.EndsWith('/') && parts.Length > 0 ? "/" : "");
        }

        var entries = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        try {
            using var zip = new ZipArchive(new MemoryStream(data));
            foreach (var entry in zip.Entries.Where(e => e.Name.Length > 0)) {
                using var content = entry.Open();
                var buffer = new MemoryStream();
                content.CopyTo(buffer);
                entries[NormalizeZipPath(entry.FullName)] = buffer.ToArray();
            }
        } catch (InvalidDataException e) {
            throw new ContainerImportException($"Not a valid .zip file: {e.Message}");
        }

        var configPath = entries.Keys
            .Where(path => Path.GetFileName(path).Equals(DeployKitConfigName, StringComparison.OrdinalIgnoreCase))
            .MinBy(path => path.Length)
            ?? throw new MissingConfigurationException(DeployKitConfigName);
        var root = configPath[..^DeployKitConfigName.Length];

        var lines = new List<string>();
        using (var reader = new StreamReader(new MemoryStream(entries[configPath]))) {
            while (reader.ReadLine() is { } line) {
                lines.Add(line);
            }
        }
        var config = FromDeployKitConfiguration(lines.ToArray());

        ContainerFile? thumbnail = null;
        if (config.ThumbnailFileName != null) {
            thumbnail = entries.TryGetValue(root + NormalizeZipPath(config.ThumbnailFileName), out var image)
                ? ContainerFile.FromBytes(config.ThumbnailFileName, image)
                : throw new ContainerPathNotFoundException(config.ThumbnailFileName, "thumbnail");
        }

        var source = root + NormalizeZipPath(config.SourceFolderName + "/");
        if (!entries.ContainsKey(source + NormalizeZipPath(config.EntryPoint))) {
            throw new ContainerPathNotFoundException(config.EntryPoint, "exec");
        }

        var files = entries
            .Where(entry => entry.Key.StartsWith(source, StringComparison.OrdinalIgnoreCase))
            .Select(entry => ContainerFile.FromBytes(entry.Key[source.Length..].Replace('/', '\\'), entry.Value))
            .ToList();
        return new ApplicationContainer(config, files.AsReadOnly(), thumbnail);
    }

    private static ApplicationContainer FromCcgame(byte[] data) {
        var package = CcgamePackage.Read(data);
        var thumbnail = package.Thumbnail == null ? null : ContainerFile.FromBytes("thumbnail.png", package.Thumbnail);

        return new ApplicationContainer(new DeployConfiguration {
            ContainerId = package.Id,
            DisplayName = package.Title,
            Description = package.Description,
            EntryPoint = package.StartupAssembly,
            RuntimeToken = package.RuntimeToken,
            SourceFolderName = "",
            ThumbnailFileName = thumbnail?.PathInContainer,
            Compatibility = DeviceCompatibility.ANY
        }, package.Files.AsReadOnly(), thumbnail);
    }

    public bool IsCompatible(DeviceFamily family) {
        if (Compatibility == DeviceCompatibility.ANY) {
            return true;
        } else if (Compatibility == DeviceCompatibility.ZUNE_HD_ONLY) {
            return family == DeviceFamily.Pavo;
        } else if (Compatibility == DeviceCompatibility.ZUNE_SD_ONLY) {
            return family is DeviceFamily.Draco or DeviceFamily.Keel or DeviceFamily.Scorpius;
        }

        throw new UnreachableException();
    }

    public override string ToString() {
        StringBuilder sb = new();
        sb.AppendLine("Application Container:");
        sb.AppendLine($"Name:          {DisplayName}");
        if (Description != null) {
            sb.AppendLine($"Description:   {Description}");
        }
        sb.AppendLine($"ContainerId:   {ContainerId}");
        sb.AppendLine($"Rumtime Token: {RuntimeToken}");
        sb.AppendLine($"Executable:    {EntryPoint}");
        sb.AppendLine($"Source Folder: {SourceFolderName}");
        if (ThumbnailFileName != null) {
            sb.AppendLine($"Thumbnail:     {ThumbnailFileName}");
        }

        return sb.ToString();
    }

}
