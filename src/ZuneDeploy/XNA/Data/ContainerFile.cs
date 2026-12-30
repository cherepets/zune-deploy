using System.Collections.ObjectModel;

namespace ZuneDeploy.XNA.Data;

public class ContainerFile {
    private readonly Func<Stream> _open;
    public string PathInContainer { get; }

    private ContainerFile(string pathInContainer, Func<Stream> open) {
        PathInContainer = pathInContainer;
        _open = open;
    }

    public static ContainerFile FromDisk(string root, string filePath) {
        return new ContainerFile(
            Path.GetRelativePath(root, filePath).Replace("/", "\\"),
            () => File.OpenRead(filePath)
        );
    }

    public static ContainerFile FromBytes(string pathInContainer, byte[] content) {
        return new ContainerFile(
            pathInContainer, 
            () => new MemoryStream(content, writable: false));
    }

    public static ReadOnlyCollection<ContainerFile> CollectFromFolder(string root) {
        return Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Select(f => ContainerFile.FromDisk(root, f))
            .ToList()
            .AsReadOnly();
    }

    public Stream Open() {
        return _open();
    }
}
