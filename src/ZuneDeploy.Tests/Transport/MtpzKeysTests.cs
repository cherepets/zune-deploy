using System.Security.Cryptography;
using ZuneDeploy.Transport.Mtpz;

namespace ZuneDeploy.Tests.Transport;

public class MtpzKeysTests {
    [Fact]
    public void CertificateMessage() {
        var keys = new ZuneMtpzKeys();
        var challenge = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();

        var certificateMessage = keys.GenerateCertificateMessage(challenge);
        var hash = Convert.ToHexString(SHA256.HashData(certificateMessage));

        // SHA-256 of the certificate message
        const string expectedHash = "EF02EEFF25B5B910981564CA09DEDF9590FA047CB94554D7EFD6EA90E7942C63";

        Assert.Equal(expectedHash, hash);
    }
}
