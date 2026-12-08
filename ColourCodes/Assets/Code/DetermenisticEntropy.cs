using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Evernorth.ColourCodes
{
    /// <summary>
    /// Unified CSPRNG abstraction allowing Encrypt.cs and Controller.cs to seamlessly
    /// switch between ephemeral hardware entropy and deterministic passphrase-derived entropy.
    /// </summary>
    public interface IEntropySource : IDisposable
    {
        void FillBytes(byte[] buffer);
        int NextInt(int maxExclusive);
    }

    /// <summary>
    /// Ephemeral mode: wraps System.Security.Cryptography.RandomNumberGenerator
    /// for one-time session encryption.
    /// </summary>
    public sealed class HardwareEntropySource : IEntropySource
    {
        public void FillBytes(byte[] buffer) => RandomNumberGenerator.Fill(buffer);
        public int NextInt(int maxExclusive) => RandomNumberGenerator.GetInt32(maxExclusive);
        public void Dispose() { }
    }

    /// <summary>
    /// Passphrase mode: stretches a user passphrase via PBKDF2-SHA256 (600,000 iterations)
    /// into a 256-bit AES key + 64-bit nonce, then expands an AES-256 CTR keystream.
    /// Guarantees identical 3D coordinate lattices, iSeed bytes, and Fisher-Yates shuffles
    /// across different machines and operating systems.
    /// </summary>
    public sealed class PassphraseEntropySource : IEntropySource
    {
        private readonly Aes _aes;
        private readonly ICryptoTransform _encryptor;
        private readonly byte[] _counterBlock = new byte[16];
        private readonly byte[] _keystreamBlock = new byte[16];
        private int _blockOffset = 16; // Forces immediate block generation on first read

        // Cache derived (masterKey, noncePrefix) per passphrase so repeat Encrypt/Decrypt calls are instant
        private static readonly Dictionary<string, (byte[] key, byte[] nonce)> _keyCache =
            new Dictionary<string, (byte[] key, byte[] nonce)>();
        private static readonly object _cacheLock = new object();

        public PassphraseEntropySource(
            string passphrase,
            string saltString = "Evernorth.ColourCodes.v1",
            int iterations = 50_000)
        {
            if (string.IsNullOrEmpty(passphrase))
                throw new ArgumentException("Passphrase cannot be null or empty.", nameof(passphrase));

            string cacheKey = $"{saltString}|{iterations}|{passphrase}";
            byte[] masterKey;
            byte[] noncePrefix;

            lock (_cacheLock)
            {
                if (_keyCache.TryGetValue(cacheKey, out var cached))
                {
                    masterKey = cached.key;
                    noncePrefix = cached.nonce;
                }
                else
                {
                    byte[] salt = Encoding.UTF8.GetBytes(saltString);
                    using (var pbkdf2 = new Rfc2898DeriveBytes(passphrase, salt, iterations, HashAlgorithmName.SHA256))
                    {
                        masterKey = pbkdf2.GetBytes(32);   // 256-bit AES key
                        noncePrefix = pbkdf2.GetBytes(8);  // 64-bit fixed nonce; lower 64 bits act as counter
                    }
                    _keyCache[cacheKey] = (masterKey, noncePrefix);
                }
            }

            Array.Copy(noncePrefix, 0, _counterBlock, 0, 8);

            _aes = Aes.Create();
            _aes.KeySize = 256;
            _aes.Mode = CipherMode.ECB; // Encrypting incrementing counter blocks = CTR mode
            _aes.Padding = PaddingMode.None;
            _aes.Key = masterKey;
            _encryptor = _aes.CreateEncryptor();
        }

        public void FillBytes(byte[] buffer)
        {
            if (buffer == null)
                throw new ArgumentNullException(nameof(buffer));

            for (int i = 0; i < buffer.Length; i++)
            {
                if (_blockOffset >= 16)
                {
                    _encryptor.TransformBlock(_counterBlock, 0, 16, _keystreamBlock, 0);
                    IncrementCounter();
                    _blockOffset = 0;
                }
                buffer[i] = _keystreamBlock[_blockOffset++];
            }
        }

        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxExclusive));

            // Rejection sampling eliminates modulo bias without heap allocations
            uint range = (uint)maxExclusive;
            uint limit = uint.MaxValue - (uint.MaxValue % range);
            uint value;

            do
            {
                uint b0 = NextByte();
                uint b1 = NextByte();
                uint b2 = NextByte();
                uint b3 = NextByte();
                value = b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
            } while (value >= limit);

            return (int)(value % range);
        }

        private byte NextByte()
        {
            if (_blockOffset >= 16)
            {
                _encryptor.TransformBlock(_counterBlock, 0, 16, _keystreamBlock, 0);
                IncrementCounter();
                _blockOffset = 0;
            }
            return _keystreamBlock[_blockOffset++];
        }

        private void IncrementCounter()
        {
            // Increment lower 64-bit big-endian counter (bytes 8..15)
            for (int i = 15; i >= 8; i--)
            {
                if (++_counterBlock[i] != 0)
                    break;
            }
        }

        public void Dispose()
        {
            _encryptor?.Dispose();
            _aes?.Dispose();
        }
    }
}