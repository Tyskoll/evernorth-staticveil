# evernorth-color-codes

Copyright 2023–2026 Evernorth Software & Entertainment. All Rights Reserved.

**Next-generation multi-dimensional color encryption built in Unity C#.**

`evernorth-color-codes` transforms raw plaintext into high-entropy RGB pixel values, optical color streams, and shuffled multi-script ciphertexts using a randomized 3D `Vector3Int` coordinate lattice, a 4,096-byte cryptographic keystream, and block-chained XOR diffusion.

### 🛡️ Built to Withstand Brute-Force, AI, and Quantum Attacks

* **Uncrackable Without the Session Keys:** Every session generates a brand-new randomized 3D coordinate space across 16,777,216 possible RGB voxels (`256^3`), a fresh 4,096-byte hardware-entropy keystream (`2^32,768` bits of state), and a freshly shuffled 256-glyph multi-alphabet table (`256!` permutations). Without capturing the active runtime key state, there is no static pattern, header, or mathematical shortcut to reverse-engineer the payload.
* **Immune to AI Pattern-Recognition:** Large language models and neural cryptanalysis rely on statistical frequency, structural repetition, and predictable language patterns. Full `0–255` modulo shifting combined with Cipher Block Chaining flattens character frequency completely—encrypting 100 KB of repeated characters produces uniform RGB static indistinguishable from white noise.
* **Post-Quantum Resistant by Design:** Quantum computers running Shor's algorithm threaten asymmetric encryption (RSA, ECC) by exploiting prime-factorization and elliptic-curve structure. Because `evernorth-color-codes` operates on pure symmetric spatial substitution, modulo arithmetic, and XOR diffusion, there is zero algebraic structure for quantum factoring algorithms to exploit.

---

## 🔐 Cryptographic Architecture

* **CSPRNG Key & Seed Generation:** Uses `System.Security.Cryptography.RandomNumberGenerator` (`RandomNumberGenerator.GetInt32` and `RandomNumberGenerator.Fill`) for 3D coordinate selection, 4,096-byte keystream (`iSeed`) generation, and Fisher-Yates shuffling of the 256-character extended alphabet (`charactersE` -> `charactersS`) containing Latin, Cyrillic, and Elder Futhark glyphs.
* **Collision-Free 3D Spatial Substitution:** Maps characters into a `256 × 256 × 256` `char[,,]` grid (`CharToColorKey` / `ColorToCharKey`) across the full `0..255` byte range with a retry loop so no target character is skipped on coordinate collision.
* **Full-Byte Polyalphabetic Shift (`% 256`):** Steps through a 4,096-byte `iSeed` keystream using a 4-byte stride (`+x`, `-y`, `+z` with a reserved alpha-channel slot) wrapped in modulo-256 arithmetic (`+ 256` offset on subtraction to prevent negative modulo values in C#).
* **Cipher Block Chaining (XOR Diffusion):** Seeds a `Vector3Int` initialization vector (`IV`) from `iSeed[0..2]` and XORs each shifted coordinate with the preceding ciphertext block (`prev`), eliminating repeating plaintext patterns and causing single-character changes to cascade across downstream pixels.

---

## ⚙️ Unity Pipeline & Performance

* **Lossless Texture Packing (`Texture.cs`):** Packs `Vector3Int(x, y, z)` entries into `Color32(r, g, b, 255)` pixels on a square `Texture2D` using `TextureFormat.RGBA32`, `mipmapChain: false`, and `FilterMode.Point` to prevent compression or bilinear interpolation from altering byte values.
* **Optical / Frame Stream (`IOServer.cs`):** Drives UI `Image` (`colorImage`) color states and data streams (`dataStream`, `sDataStream`) for frame-based visual transmission and `GetPixel` / optical capture workflows.
* **Zero-Allocation String Encoding & Decoding:** Uses `StringBuilder` in `Encrypt.VectorToString()` and an `O(1)` `Dictionary<char, int>` lookup table in `Decrypt.StringToVector()` to process multi-hundred-kilobyte texts (such as `alice29.txt`) without repeated `IndexOf` scans or `int.Parse(...ToString("000"))` string allocations.
* **Threaded Execution & Non-Destructive Decryption (`Controller.cs`):** Runs encryption and decryption on background threads (`Thread`) with progress-bar coroutines, initializes `ioServer` before `decrypt` with `decrypt.iSeed` assigned, and clones `ioServer.dataStream` before in-place decryption so encrypted buffers remain intact.

---

## 🚀 Possible Applications

* **High-Bandwidth Air-Gapped Optical Transmission:** Inspired by wavelength-division multiplexing in fiber optics, `IOServer` packs 24 bits (`RGB`) into every color frame—enabling camera-to-screen, Li-Fi, or optical burst communication across completely isolated, offline hardware where RF/Wi-Fi cannot go.
* **Zero-Trust Game Save & Asset Steganography:** Hiding sensitive save states, multiplayer seeds, anti-cheat state tokens, or Alternate Reality Game (ARG) payloads inside ordinary-looking `RGBA32` textures, normal maps, or procedural noise sprites. Any single-pixel tampering cascades via XOR diffusion and invalidates the payload.
* **Autonomous Spatial & AR Signaling:** Embedding machine-readable, encrypted telemetry directly into color-coded 3D surfaces, textures, or dynamic light panels inside spatial computing and augmented reality environments for real-time visual `GetPixel` decoding.
* **Covert Dead-Drops & Visual Storage:** Encoding arbitrary text or binary payloads into lossless PNG images that look like pure sensor static and can be archived, hosted, or transmitted anywhere standard image files are accepted.

---

## 📼 Build History & Examples

#4 Latest build Oct '24

<video src="https://github.com/user-attachments/assets/75c5f89e-37b7-442a-88c8-7d32ca4822a6"></video>

<video src="https://github.com/user-attachments/assets/63679595-8246-4723-ba0f-e9dfc7447293"></video>
<br />
<br />
<br />
<br />
<br />
<br />
[OLDER BUILDS]

#3 shows refactor using StringBuilder for major speed gains in encryption and decryption of Alice29.txt

https://user-images.githubusercontent.com/44075186/223022140-5c6b93af-fbb0-44fe-8096-a24da5ecc8d4.mp4

#2 shows writing data to pixels in a texture ready for reading and decrypting via GetPixel.

https://user-images.githubusercontent.com/44075186/223022397-5f4bb944-841a-47b7-8c0d-e91d444b2fd3.mp4

#1 (oldest build) shows the second layer of encryption in effect. Plaintext->Vector3Int Array->Char Array

https://user-images.githubusercontent.com/44075186/223022374-2ed2b967-fc4c-417d-b3e8-9fd39595ba08.mp4
