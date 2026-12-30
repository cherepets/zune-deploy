/*
    MTPZ trusted-app handshake mostly based on from Android File Transfer for Linux
    (mtp/mtpz/TrustedApp.cpp)

    This library is free software; you can redistribute it and/or modify it
    under the terms of the GNU Lesser General Public License as published by
    the Free Software Foundation; either version 2.1 of the License,
    or (at your option) any later version.

    This library is distributed in the hope that it will be useful, but
    WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
    Lesser General Public License for more details.

    You should have received a copy of the GNU Lesser General Public License
    along with this library; if not, write to the Free Software Foundation,
    Inc., 59 Temple Place, Suite 330, Boston, MA 02111-1307 USA
*/

using System.Numerics;
using System.Security.Cryptography;

namespace ZuneDeploy.Transport.Mtpz;

/// <summary>
/// Private key and certificate from .mtpz-data (TrustedApp::Keys struct)
/// </summary>
internal sealed class MtpzKeys {
    /// <summary>
    /// mod from TrustedApp::Keys
    /// </summary>
    public BigInteger Modulus { get; private set; }

    /// <summary>
    /// pkey from TrustedApp::Keys
    /// </summary>
    public BigInteger PrivateExponent { get; private set; }

    /// <summary>
    /// certificate from TrustedApp::Keys
    /// </summary>
    public byte[] Certificate { get; private set; }

    /// <summary>
    /// RSA_size(rsa) in TrustedApp (modulus length in bytes)
    /// </summary>
    public int RsaSize { get; private set; }

    /// <summary>
    /// TrustedApp::LoadKeys
    /// Read from .mtpz-data file, hex values by lines:
    /// - exp, public exponent
    /// - skey // not needed
    /// - mod
    /// - pkey
    /// - certificate
    /// </summary>
    /// <param name="path">.mtpz-data file path</param>
    public MtpzKeys(string path) {
        var lines = File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        var modulus = Convert.FromHexString(lines[2]);
        Modulus = new BigInteger(modulus, isUnsigned: true, isBigEndian: true);
        PrivateExponent = new BigInteger(Convert.FromHexString(lines[3]), isUnsigned: true, isBigEndian: true);
        Certificate = Convert.FromHexString(lines[4]);
        // Ignore leading zeros
        RsaSize = modulus.SkipWhile(b => b == 0).Count();
    }

    /// <summary>
    /// TrustedApp::Keys::GenerateCertificateMessage
    /// Generate certificate message for SendWMDRMPDAppRequest
    /// </summary>
    /// <param name="challenge">Challenge to verify response <see cref="VerifyResponse"/></param>
    /// <returns>
    /// Certificate message for SendWMDRMPDAppRequest
    /// </returns>
    public byte[] GenerateCertificateMessage(byte[] challenge) {
        var message = new byte[7 + Certificate.Length + 2 + challenge.Length + 3 + RsaSize];
        var src = 0;
        message[src++] = 0x02;
        message[src++] = 0x01;
        message[src++] = 0x01;
        message[src++] = 0x00;
        message[src++] = 0x00;
        message[src++] = (byte)(Certificate.Length >> 8);
        message[src++] = (byte)Certificate.Length;
        Buffer.BlockCopy(Certificate, 0, message, src, Certificate.Length);
        src += Certificate.Length;

        message[src++] = (byte)(challenge.Length >> 8);
        message[src++] = (byte)challenge.Length;
        Buffer.BlockCopy(challenge, 0, message, src, challenge.Length);
        src += challenge.Length;

        var salt = new byte[20 + 8];
        SHA1.HashData(message.AsSpan(2, src - 2)).CopyTo(salt, 8);
        var hash = SHA1.HashData(salt);

        var key = Hkdf(hash, 107);

        var signature = new byte[RsaSize];
        signature[106] = 1;
        hash.CopyTo(signature, 107);
        for (var i = 0; i < 107; i++) {
            signature[i] ^= key[i];
        }

        signature[0] &= 127;
        signature[127] = 188;

        message[src++] = 1;
        message[src++] = 0;
        message[src++] = (byte)signature.Length;

        GetRawPrivate(signature).CopyTo(message, src);

        return message;
    }

    /// <summary>
    /// TrustedApp::Keys::VerifyResponse
    /// Verifies response from GetWMDRMPDAppResponse and return CMAC key
    /// </summary>
    /// <param name="message">Response from GetWMDRMPDAppResponse</param>
    /// <param name="originalChallenge">Challenge that was passed into <see cref="GenerateCertificateMessage"/></param>
    /// <returns>CMAC key</returns>
    public byte[] VerifyResponse(byte[] message, byte[] originalChallenge) {
        var src = 0;
        void CheckMore(byte[] array, int size) {
            if (src + size > array.Length) {
                throw new InvalidDataException("MTPZ: input buffer overrun");
            }
        }

        CheckMore(message, 4);
        if (message[src++] != 2 || message[src++] != 2) {
            throw new InvalidDataException("MTPZ: invalid tag");
        }

        var signatureSize = message[src++] << 8;
        signatureSize += message[src++];

        if (signatureSize < 0x80 || signatureSize != RsaSize) {
            throw new InvalidDataException("MTPZ: invalid signature size");
        }

        CheckMore(message, signatureSize);
        var signature = GetRawPrivate(message.AsSpan(src, signatureSize));
        src += signatureSize;

        var hash = Hkdf(signature.AsSpan(21, 107), 20);
        for (var i = 0; i < 20; i++) {
            signature[1 + i] ^= hash[i];
        }
        var key = Hkdf(signature.AsSpan(1, 20), 107);
        for (var i = 0; i < 107; i++) {
            signature[21 + i] ^= key[i];
        }

        var aesKey = signature[0x70..];

        CheckMore(message, 4);
        if (message[src++] != 0 || message[src++] != 0) {
            throw new InvalidDataException("MTPZ: invalid record");
        }

        var payloadSize = message[src++] << 8;
        payloadSize += message[src++];
        CheckMore(message, payloadSize);
        var payload = Decrypt(aesKey, message.AsSpan(src, payloadSize));

        src = 0;
        if (payload[src++] != 1) {
            throw new InvalidDataException("MTPZ: decryption failed");
        }

        var certificateSize = payload[src++] << 24;
        certificateSize |= payload[src++] << 16;
        certificateSize |= payload[src++] << 8;
        certificateSize |= payload[src++];
        CheckMore(payload, certificateSize);
        src += certificateSize;

        CheckMore(payload, 2);
        var challengeSize = payload[src++] << 8;
        challengeSize |= payload[src++];
        if (challengeSize != originalChallenge.Length) {
            throw new InvalidDataException("MTPZ: invalid challenge size");
        }

        CheckMore(payload, challengeSize);
        if (!payload.AsSpan(src, challengeSize).SequenceEqual(originalChallenge)) {
            throw new InvalidDataException("MTPZ: challenge does not match");
        }
        src += challengeSize;
        // Challenge matches...

        CheckMore(payload, 2);
        challengeSize = payload[src++] << 8;
        challengeSize |= payload[src++];

        CheckMore(payload, challengeSize);
        src += challengeSize;

        CheckMore(payload, 3);
        if (payload[src++] != 1) {
            throw new InvalidDataException("MTPZ: invalid signature");
        }

        signatureSize = payload[src++] << 8;
        signatureSize |= payload[src++];
        CheckMore(payload, signatureSize);
        src += signatureSize;

        CheckMore(payload, 3);
        if (payload[src++] != 1) {
            throw new InvalidDataException("MTPZ: invalid cmac record");
        }
        challengeSize = payload[src++] << 8;
        challengeSize |= payload[src++];
        CheckMore(payload, challengeSize);

        return payload.AsSpan(src, challengeSize).ToArray();
    }

    /// <summary>
    /// TrustedApp::Keys::SignResponse
    /// Generate response to prove that <see cref="VerifyResponse"/> decrypted CMAC
    /// </summary>
    /// <param name="key">CMAC key from <see cref="VerifyResponse"/></param>
    /// <returns>Message for SendWMDRMPDAppRequest</returns>
    public static byte[] SignResponse(byte[] key) {
        var text = new byte[16];
        text[15] = 1;

        var message = new byte[20];
        message[0] = 2;
        message[1] = 3;
        message[2] = 0;
        message[3] = 16;
        Cmac(key[..16], text).CopyTo(message, 4);
        return message;
    }

    /// <summary>
    /// TrustedApp::Keys::SignSessionRequest
    /// Generate parameters for XNAOpenSession
    /// </summary>
    /// <param name="key">CMAC key from <see cref="VerifyResponse"/></param>
    /// <returns>Message for XNAOpenSession</returns>
    public static uint[] SignSessionRequest(byte[] key) {
        var signaure = key.AsSpan(16, 4);
        var cmac = Cmac(key[..16], signaure);
        var src = 0;
        var result = new uint[4];
        for (var i = 0; i < 4; i++) {
            uint value = 0;
            for (var j = 0; j < 4; j++) {
                value |= (uint)cmac[src++] << ((3 - j) << 3);
            }
            result[i] = value;
        }
        return result;
    }

    // TrustedApp::Keys::HKDF
    private static byte[] Hkdf(ReadOnlySpan<byte> message, int keySize) {
        const int blockSize = 20;
        var blocks = (keySize + blockSize - 1) / blockSize;
        var key = new byte[blocks * blockSize];
        var ctr = new byte[message.Length + 4];
        message.CopyTo(ctr);

        for (var i = 0; i < blocks; i++) {
            ctr[message.Length] = (byte)(i >> 24);
            ctr[message.Length + 1] = (byte)(i >> 16);
            ctr[message.Length + 2] = (byte)(i >> 8);
            ctr[message.Length + 3] = (byte)i;
            SHA1.HashData(ctr).CopyTo(key, i * blockSize);
        }

        return key;
    }

    // TrustedApp::Keys::Decrypt
    private static byte[] Decrypt(byte[] key, ReadOnlySpan<byte> data) {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.DecryptCbc(data, new byte[16], PaddingMode.None);
    }

    // TrustedApp::Keys::CMAC
    private static byte[] Cmac(byte[] key, ReadOnlySpan<byte> data) {
        static byte[] DeriveSubkey(byte[] b) {
            var r = new byte[16];
            var carry = 0;
            for (var i = 15; i >= 0; i--) {
                r[i] = (byte)((b[i] << 1) | carry);
                carry = (b[i] >> 7) & 1;
            }
            if ((b[0] & 0x80) != 0) {
                r[15] ^= 0x87;
            }
            return r;
        }
        static byte[] EncryptEcb(byte[] key, byte[] block) {
            using var aes = Aes.Create();
            aes.Key = key;
            return aes.EncryptEcb(block, PaddingMode.None);
        }

        var subkey = DeriveSubkey(EncryptEcb(key, new byte[16]));
        var block = new byte[16];
        data.CopyTo(block);
        if (data.Length < 16) {
            block[data.Length] = 0x80;
            subkey = DeriveSubkey(subkey);
        }
        for (var i = 0; i < 16; i++) {
            block[i] ^= subkey[i];
        }
        return EncryptEcb(key, block);
    }

    // RSA_private_decrypt with RSA_NO_PADDING (see: openssl/include/openssl/rsa.h)
    // Used both to sign our certificate message and to decrypt the response
    private byte[] GetRawPrivate(ReadOnlySpan<byte> input) {
        var m = BigInteger.ModPow(new BigInteger(input, isUnsigned: true, isBigEndian: true), PrivateExponent, Modulus);
        var bytes = m.ToByteArray(isUnsigned: true, isBigEndian: true);
        var result = new byte[RsaSize];
        bytes.CopyTo(result, RsaSize - bytes.Length);
        return result;
    }
}
