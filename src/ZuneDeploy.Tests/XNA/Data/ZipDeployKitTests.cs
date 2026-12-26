using ZuneDeploy.XNA.Data;

namespace ZuneDeploy.Tests.XNA.Data;

public class ZipDeployKitTests {
    private static readonly string SamplePath = Path.Combine(AppContext.BaseDirectory, "XNA", "Data", "Samples", "ResetButton.zip");

    [Fact]
    public void ReadsMetadata() {
        var app = ApplicationContainer.FromFile(new FileInfo(SamplePath));

        Assert.Equal(new Guid("f1fba3c3-aef1-4386-8047-09ce03168f81"), app.ContainerId);
        Assert.Equal("Reset", app.DisplayName);
        Assert.Equal("Reset Button. Created by Yamagushi.", app.Description);
        Assert.Equal("exploiter.exe", app.EntryPoint);
        Assert.Equal(DeviceCompatibility.ZUNE_HD_ONLY, app.Compatibility);
        Assert.Equal(RuntimeContainer.DefaultRuntimeToken, app.RuntimeToken);
    }

    [Fact]
    public void ReadsFilesFromSourceFolder() {
        var app = ApplicationContainer.FromFile(new FileInfo(SamplePath));

        Assert.Equal(["Content\\Reset.exe", "exploiter.exe", "exploiter.pdb"], app.Files.Select(f => f.PathInContainer).Order());

        var exe = ReadAll(app.Files.Single(f => f.PathInContainer == "exploiter.exe"));
        Assert.Equal(6656, exe.Length);
        Assert.Equal("MZ"u8.ToArray(), exe[..2]);
    }

    [Fact]
    public void ReadsThumbnail() {
        var app = ApplicationContainer.FromFile(new FileInfo(SamplePath));

        var thumbnail = ReadAll(app.Thumbnail!);
        Assert.Equal(2035, thumbnail.Length);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, thumbnail[..4]);
    }

    [Fact]
    public void RejectsDamagedFiles() {
        var data = File.ReadAllBytes(SamplePath);

        Assert.Throws<ContainerImportException>(() => ApplicationContainer.FromFile(WriteTempFile(data[..^100], ".zip")));
        Assert.Throws<ContainerImportException>(() => ApplicationContainer.FromFile(WriteTempFile([1, 2, 3, 4], ".zip")));
    }

    private static FileInfo WriteTempFile(byte[] data, string extension) {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + extension);
        File.WriteAllBytes(path, data);
        return new FileInfo(path);
    }

    private static byte[] ReadAll(ContainerFile file) {
        using var stream = file.Open();
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
