using System.Numerics;

namespace ZuneDeploy.Transport.Mtpz;

internal sealed class ZuneMtpzKeys : MtpzKeys {
    private const string ModulusBase64 = "ytDUw1c0LdetlZpQKdPTFpcrm5/iNPCLp7a/87UiUFsW9S0hjGk1l7KED5CAen93iZ10VNvCARck1FYDoTZoLDtPpDohsgH/PY7+Fs3aXqbSJd10xo0JuEU207IpK+uD0dDbtpImHusuvv6yGxg2x+GYZPQZjOhP4gM/vvzTd+U=";
    private const string PrivateExponentBase64 = "ee4ie22pyQWpLg+fsgXPGf24Ec+FRx52V1XfAL0c7AJXQv7m9Gsr9Q81pcXR99M6Ilmu3nVfpRgs5BryA7GZ3iulz4Afy0yIY7PEDP2xjJmF3a2HEGGIAv2JaRJ8Xw/VKTH3ShEILieJDPvRGuIbNhHlQhLZ5CaYAfhNT35OpgE=";
    private const string CertificateBase64 = "AgAAATUBAAAAALUBAAAAAQAAAAAAAAAAAAAAAAAAAAAAElp1bmUgU29mdHdhcmUgQ0EgMQABAAEAgDNu5qoHv7P/0EAkzsOL5kl+9g49f2guD/FebGX/YTveF2+tcTeIToCoE89TwxAapRueT1SyT9UUzcUJtrceH0hRPfBkRNm1WWPoEhxMabZ9ahMU+XPJWFwpu5kK1/0VHbvLT57X3+KSuk7Zxqz1jmre71uHehwVRXQmNJFpRkWbCUslnthe8CsIoxjmev1owomoxqYbyAI8qH/jZ73MCFbD0VdYyGblP7UuhuxWnJwHCiIXT718Tc05XsaFMBY0Uc4fWIBEoG67labUvmiwiaTyWmEv/OpWwcP4pogMBXbyZXS2T/g9KGjw/jaWvIQlSHrgYtSKrf0IipeHuAaBC+0AAAE3AQAAAAC3AwAAAAAAAAAAAAAAAAAAAAAAAAAAABRadW5lIFNvZnR3YXJlIExlYWYgMQABAAEAgOV30/y+PwPiT+iMGfRkmOHHNhgbsv6+LuseJpK229DRg+srKbLTNkW4CY3GdN0l0qZe2s0W/o49/wGyITqkTzssaDahA1bUJBcBwttUdJ2Jd396gJAPhLKXNWmMIS31FltQIrXzv7ani/A04p+bK5cW09MpUJqVrdctNFfD1NDKfurJd29Nc6Sq/YlrqlqGhcBdW3RmZSGEgWde1imyVTqd8D10WGbFzyQDUadsbbvQKDDl9HLirSRYfHyrYBj92TTAk99ByrYYfm4e6buN1Zn5ohD0BR/N/VUojZdhyiLDIZ5yJHZGq1BQsLLHfx37b5VFZANhonyvzFnzJELiG3s=";

    public ZuneMtpzKeys() {
        var modulus = Convert.FromBase64String(ModulusBase64);
        Modulus = new BigInteger(modulus, isUnsigned: true, isBigEndian: true);
        PrivateExponent = new BigInteger(Convert.FromBase64String(PrivateExponentBase64), isUnsigned: true, isBigEndian: true);
        Certificate = Convert.FromBase64String(CertificateBase64);
        RsaSize = modulus.SkipWhile(b => b == 0).Count();
    }
}
