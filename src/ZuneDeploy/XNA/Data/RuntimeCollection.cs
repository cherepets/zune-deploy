using System.Collections;
using System.Collections.ObjectModel;
using ZuneDeploy.Transport;

namespace ZuneDeploy.XNA.Data;

public class RuntimeCollection : IReadOnlyCollection<RuntimeContainer> {
    private const string ResourceRoot = "DeployableRuntimes/";
    private readonly ReadOnlyCollection<RuntimeContainer> _runtimes;

    public RuntimeCollection() {
        var assembly = typeof(RuntimeCollection).Assembly;
        _runtimes = assembly
            .GetManifestResourceNames()
            .Select(name => (Name: name, Path: name.Replace('\\', '/')))
            .Where(r => r.Path.StartsWith(ResourceRoot))
            .Select(r => (r.Name, Parts: r.Path[ResourceRoot.Length..].Split('/', 2)))
            .GroupBy(r => r.Parts[0])
            .Select(g => RuntimeContainer.FromResources(assembly, g.Select(r => (r.Name, r.Parts[1].Replace('/', '\\')))))
            .ToList().AsReadOnly();
    }

    public RuntimeContainer? GetLatestContainerForToken(string token, DeviceFamily deviceFamily) {
        return _runtimes
            .Where(r => r.RuntimeToken == token && r.IsCompatible(deviceFamily))
            .OrderBy(r => r.Version)
            .FirstOrDefault();
    }

    #region IReadOnlyCollection
    public int Count => _runtimes.Count;
    public IEnumerator<RuntimeContainer> GetEnumerator() => _runtimes.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _runtimes.GetEnumerator();
    #endregion
}
