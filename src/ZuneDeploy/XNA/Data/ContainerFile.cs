using System.Collections.ObjectModel;
using System.Reflection;

namespace ZuneDeploy.XNA.Data;

/// <summary>
/// A deployable file from app container
/// </summary>
public class ContainerFile {
    /// <summary>
    /// Path relative to app container
    /// </summary>
    public string PathInContainer { get; }

    private readonly Func<Stream> _open;

    /// <summary>
    /// Ctor is private, use <see cref="FromDisk"/> or <see cref="FromBytes"/> to instantiate <see cref="ContainerFile"/>
    /// </summary>
    /// <param name="pathInContainer">Path relative to app container</param>
    /// <param name="open">A function returning stream that will read this file</param>
    private ContainerFile(string pathInContainer, Func<Stream> open) {
        PathInContainer = pathInContainer;
        _open = open;
    }

    /// <summary>
    /// Read <see cref="ContainerFile"/> from file in local FS
    /// </summary>
    /// <param name="root">Root directory absolute path</param>
    /// <param name="filePath">Specific file absolute path</param>
    /// <returns><see cref="ContainerFile"/> instance</returns>
    public static ContainerFile FromDisk(string root, string filePath) {
        return new ContainerFile(
            Path.GetRelativePath(root, filePath).Replace("/", "\\"),
            () => File.OpenRead(filePath)
        );
    }

    /// <summary>
    /// Read <see cref="ContainerFile"/> from memory
    /// </summary>
    /// <param name="pathInContainer">Path relative to app container</param>
    /// <param name="content">File bytes (already read externally)</param>
    /// <returns><see cref="ContainerFile"/> instance</returns>
    public static ContainerFile FromBytes(string pathInContainer, byte[] content) {
        return new ContainerFile(
            pathInContainer, 
            () => new MemoryStream(content, writable: false));
    }

    /// <summary>
    /// Read <see cref="ContainerFile"/> from embedded resource
    /// </summary>
    /// <param name="pathInContainer">Path relative to app container</param>
    /// <param name="assembly">Assembly containing the resource</param>
    /// <param name="resourceName">Name of the resource</param>
    /// <returns></returns>
    public static ContainerFile FromResource(string pathInContainer, Assembly assembly, string resourceName) {
        return new ContainerFile(
            pathInContainer,
            () => assembly.GetManifestResourceStream(resourceName)!);
    }

    /// <summary>
    /// Collect all files in src folder
    /// </summary>
    /// <param name="root"></param>
    /// <returns>Collection of <see cref="ContainerFile"/> instances</returns>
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
