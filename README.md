# StaticVeil: RGB Carrier (SV-AEAD)

Copyright 2023–2026 Evernorth Software & Entertainment. All Rights Reserved.

**Authenticated visual and optical data-carrier workstation built in Unity C# and WebCrypto HTML5.**

`StaticVeil` encrypts UTF-8 payloads using standard authenticated symmetric encryption (**AES-256-CTR + HMAC-SHA256**) and packs the resulting ciphertext into lossless `RGBA32` pixel matrices, sequential RGB optical streams, and deterministic 256-glyph text carriers with 100% bit-exact parity between Unity and the browser.

![StaticVeil v0.2 Interface](Screenshots/v0.2%20Interface.png)

> **Live Web Demo:** Try the browser workstation at **[evernorth.net/StaticVeil.html](https://evernorth.net/StaticVeil.html)** (runs 100% locally in the browser using native WebCrypto with zero backend).

### Standard Authenticated Encryption & Visual Transport

- **Proven Symmetric Confidentiality (`AES-256-CTR` + `PBKDF2-SHA256`):** Each encryption generates a fresh 16-byte CSPRNG `IV` and derives 64 bytes (512 bits) of key material from the user passphrase over **310,000 iterations** (per OWASP recommendations), splitting them into an independent 32-byte encryption key (`encKey`) and 32-byte authentication key (`macKey`). Like any modern symmetric construction, `AES-256-CTR` flattens statistical byte frequency—encrypting 100 KB of repeated characters produces uniform RGB static (~7.99 bits/byte Shannon entropy) with no algebraic structure vulnerable to Shor's algorithm.
- **Tamper & Wrong-Key Rejection (`HMAC-SHA256` Encrypt-then-MAC):** A 32-byte `HMAC-SHA256` authentication tag is computed over `IV || CipherLenBE || CipherBytes` and verified in constant time **before** decryption. Any modified pixel, lossy recompression, truncated carrier, or incorrect passphrase immediately fails verification (`AUTH TAG MISMATCH`) instead of producing corrupted plaintext.
- **Self-Contained 52-Byte AEAD Wire Frame:** Every PNG and 256-glyph carrier embeds `[16B IV] + [4B Big-Endian uint32 Length] + [32B HMAC-SHA256 Tag]` ahead of the ciphertext, enabling seamless cross-platform decryption between Unity C# and `StaticVeil.html` with zero out-of-band metadata.

---

## Cryptographic & Carrier Architecture

- **Key Derivation & Keystream Preview (`Encrypt.cs`):** Supports both ephemeral session keys via `System.Security.Cryptography.RandomNumberGenerator` and deterministic cross-platform keys derived via **PBKDF2-HMAC-SHA256** (`310,000` iterations) expanded through **AES-256-CTR** (including a 4,096-byte `iSeed` diagnostic stream preview).
- **Authenticated Encrypt-then-MAC Pipeline (`Encrypt.cs` & `Decrypt.cs`):** Encrypts raw UTF-8 bytes directly in `AES-256-CTR` mode and authenticates the wire header and ciphertext with `HMAC-SHA256` using constant-time tag comparison (`ConstantTimeEquals`).
- **3-Bytes-Per-Pixel Matrix Packing (`Texture.cs`):** Packs `3 bytes` (`R, G, B`) into every active pixel on a square `Texture2D` using `TextureFormat.RGBA32`, `mipChain: false`, and `FilterMode.Point` in top-to-bottom, left-to-right scanline order (matching HTML5 `<canvas>` `ImageData` 1:1). Active payload pixels use `Alpha = 255` and unused square-grid padding pixels use `Alpha = 0`, while exact byte boundaries are preserved by the 52-byte wire header.
- **Deterministic 256-Glyph Bijection (`Encrypt.cs` & `Decrypt.cs`):** Maps each byte (`0x00–0xFF`) 1:1 to a deterministic set of 256 printable Unicode characters (`StringBuilder` encoding + `O(1)` `Dictionary<char, byte>` reverse lookup) for lossless text-only transport at `1 glyph = 1 byte`.

---

## Unity Pipeline & Performance

- **Lossless Texture Packing & PNG Round-Trip (`Texture.cs` & `Controller.cs`):** Exports and imports lossless `RGBA32` PNG carriers with nearest-neighbor `FilterMode.Point` sampling, hover pixel coordinate/RGBA inspection (`OnPointerMove`), and Shannon entropy telemetry.
- **Optical / Frame Stream (`IOServer.cs`):** Broadcasts a sliding 3-byte `(R, G, B)` window across the active ciphertext at configurable frame rates (`1–60 FPS`) for frame-based visual transmission and optical capture workflows.
- **Coroutine Execution & Large-Payload Handling (`Controller.cs`):** Runs encryption, PNG generation, and authenticated decryption asynchronously via Unity coroutines with progress-bar updates, lazy TMP glyph rendering, and 8,192-character inline preview truncation (holding full multi-hundred-kilobyte payloads such as `alice29.txt` in memory for instant clipboard copy and round-trip verification).

---

## Possible Applications

- **Air-Gapped Optical Transmission Experiments:** Inspired by wavelength-division multiplexing in fiber optics, `IOServer` packs 24 bits (`RGB`) into every color frame—enabling camera-to-screen, Li-Fi, or optical burst communication across isolated, offline hardware.
- **Game Save & ARG Payload Packaging:** Embedding authenticated save states, multiplayer seeds, or Alternate Reality Game (ARG) payloads inside `RGBA32` textures or procedural noise sprites where any pixel alteration is immediately detected by the `HMAC-SHA256` tag.
- **Spatial & AR Visual Signaling:** Embedding machine-readable, authenticated telemetry into color-coded 3D surfaces or dynamic light panels inside spatial computing and augmented reality environments.
- **Lossless Visual Archiving & Dead-Drops:** Encoding arbitrary UTF-8 payloads into standard lossless PNG images that can be archived, hosted, or transmitted anywhere lossless image files are supported.

---

## Build History & Examples

[OLDER BUILDS]

#4 Build Oct '24

<video src="https://github.com/user-attachments/assets/75c5f89e-37b7-442a-88c8-7d32ca4822a6"></video>

<video src="https://github.com/user-attachments/assets/63679595-8246-4723-ba0f-e9dfc7447293"></video>

#3 shows refactor using StringBuilder for major speed gains in encryption and decryption of Alice29.txt

https://user-images.githubusercontent.com/44075186/223022140-5c6b93af-fbb0-44fe-8096-a24da5ecc8d4.mp4

#2 shows writing data to pixels in a texture ready for reading and decrypting via GetPixel.

https://user-images.githubusercontent.com/44075186/223022397-5f4bb944-841a-4723-ba0f-e91d444b2fd3.mp4

#1 (oldest build) shows the second layer of encryption in effect. Plaintext->Vector3Int Array->Char Array

https://user-images.githubusercontent.com/44075186/223022374-2ed2b967-fc4c-417d-b3e8-9fd39595ba08.mp4
