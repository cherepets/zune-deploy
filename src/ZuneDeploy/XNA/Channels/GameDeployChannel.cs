using ZuneDeploy.Transport;
using ZuneDeploy.XNA.Data;
using ZuneDeploy.XNA.Protocol;

namespace ZuneDeploy.XNA.Channels;

public class GameDeployChannel : Channel, IFileDeployChannel {
    private static readonly Guid _channelGuid = new("AA3C2881-4EB9-4af6-8137-635C2E64CE4A");

    private GameDeployChannel(Schema schema, ServiceStream stream) : base(schema, stream) { }

    public static async Task<GameDeployChannel> OpenAsync(Client client) {
        var (schema, stream) = await ConnectAsync(client, _channelGuid);
        return new GameDeployChannel(schema, stream);
    }

    public Task<bool> OpenContainerAsync(ApplicationContainer container) {
        return OpenGameContainerAsync(container.ContainerId, container.DisplayName);
    }

    /// <summary>
    /// Opens a Game Container
    /// </summary>
    /// <param name="containerId">Id of container to open</param>
    /// <param name="titleName">Name of the container. Will be capped to 127 characters</param>
    /// <returns>True if the container was already open</returns>
    public Task<bool> OpenGameContainerAsync(Guid containerId, string titleName) {
        if (titleName.Length > 127) {
            titleName = titleName[..127];
        }
        return InvokeAsync<bool>("OpenGameContainer", containerId, titleName);
    }

    /// <summary>
    /// ?
    /// </summary>
    /// <param name="containerId"></param>
    /// <param name="titleName"></param>
    /// <param name="requestedContainerCookie"></param>
    /// <returns>Opened Container Cookie</returns>
    public Task<long> OpenSpecificGameContainerAsync(Guid containerId, string titleName, long requestedContainerCookie) {
        if (titleName.Length > 127) {
            titleName = titleName[..127];
        }
        return InvokeAsync<long>("OpenSpecificGameContainer", containerId, titleName, requestedContainerCookie);
    }

    /// <summary>
    /// Closes the currently open game container
    /// </summary>
    public Task CloseGameContainerAsync() {
        return InvokeAsync("CloseGameContainer");
    }

    /// <summary>
    /// Deletes a game container
    /// </summary>
    /// <param name="containerId">Id of container to delete</param>
    public Task DeleteGameContainerAsync(Guid containerId) {
        return InvokeAsync("DeleteGameContainer");
    }

    /// <summary>
    /// Upload the specified file to the currently opened game container
    /// </summary>
    /// <param name="pathInContainer">File path in the container on the Zune</param>
    /// <param name="fileContent">File to upload</param>
    /// <exception cref="Exception">Thrown if file is bigger than 2 GB</exception>
    public Task PutFileInContainerAsync(string pathInContainer, Stream fileContent) {
        ChannelValidation.ValidateFileStream(fileContent);
        ChannelValidation.ValidateFilePath(pathInContainer);
        return InvokeAsync("PutFileInContainer", pathInContainer, fileContent);
    }

    /// <summary>
    /// Remove the specified file from the currently opened game container
    /// </summary>
    /// <param name="pathInContainer">File path in the container on the Zune</param>
    /// <returns>True if file was removed</returns>
    public Task<bool> RemoveFileFromContainerAsync(string pathInContainer) {
        ChannelValidation.ValidateFilePath(pathInContainer);
        return InvokeAsync<bool>("RemoveFileFromContainer", pathInContainer);
    }



    public Task<object> PutGamePropertiesAsync(ApplicationContainer container, int xnaFrameworkVersion) {
        return PutGamePropertiesAsync(container.ContainerId, container.DisplayName, container.Description ?? "", "", container.EntryPoint, xnaFrameworkVersion);
    }

    public Task<object> PutGamePropertiesAsync(Guid containerId, string name, string description, string copyright, string startupAssembly, int xnaFrameworkVersion) {
        if (name.Length > 127) {
            name = name.Substring(0, 127);
        }
        return InvokeAsync("PutGameProperties", containerId, name, description, copyright, startupAssembly, xnaFrameworkVersion);
    }

    public Task<object> PutGamePropertiesExAsync(ApplicationContainer container) {
        return PutGamePropertiesExAsync(container.ContainerId, container.DisplayName, container.Description ?? "", container.EntryPoint, container.RuntimeToken);
    }

    public Task<object> PutGamePropertiesExAsync(Guid containerId, string name, string description, string startupAssembly, string runtimeProfile) {
        if (name.Length > 127) {
            name = name.Substring(0, 127);
        }
        return InvokeAsync("PutGamePropertiesEx", containerId, name, description, startupAssembly, runtimeProfile);
    }

    /// <summary>
    /// Sets the Thumbnail for the currently open container
    /// </summary>
    /// <param name="thumbnailContent">Thumbnail to upload</param>
    /// <exception cref="Exception">Thrown if Thumbnail is bigger than 16.384 bytes</exception>
    public Task PutThumbnailInContainerAsync(Stream thumbnailContent) {
        if (thumbnailContent.Length > 16384) {
            throw new Exception("Thubnail too big");
        }
        return InvokeAsync("PutThumbnailInContainer", thumbnailContent);
    }

    /// <summary>
    /// Remove the Thumbnail from the currently open container
    /// </summary>
    public Task ClearThumbnailAsync() {
        return InvokeAsync("ClearContainThumbnail");
    }
}
