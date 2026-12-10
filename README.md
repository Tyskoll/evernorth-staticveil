# StaticVeil

**Authenticated visual & optical data carrier**

StaticVeil encrypts UTF-8 payloads with standard authenticated encryption (**AES-256-CTR + HMAC-SHA256**) and packs the resulting ciphertext into lossless RGBA32 images, sequential RGB optical streams, and deterministic 256-glyph text carriers.

Unity C# and browser (WebCrypto) implementations are bit-exact.

![StaticVeil v0.2 Interface](Screenshots/v0.2%20Interface.png)

**Live demo:** [evernorth.net/StaticVeil.html](https://evernorth.net/StaticVeil.html)  
(runs entirely in the browser, no backend)

---

## Cryptography

- **Key derivation**  
  PBKDF2-HMAC-SHA256, 310 000 iterations (OWASP recommendation).  
  Produces 64 bytes of key material: 32-byte encryption key + 32-byte MAC key.

- **Encryption**  
  AES-256-CTR with a fresh 16-byte random IV.

- **Authentication**  
  HMAC-SHA256 (Encrypt-then-MAC) over `IV || length || ciphertext`.  
  Constant-time comparison. Any modification or wrong passphrase fails with `AUTH TAG MISMATCH` before any plaintext is released.

- **Wire format** (52-byte header)  
  ```
  [16-byte IV] [4-byte big-endian length] [32-byte HMAC tag] [ciphertext…]
  ```
  Self-contained. No out-of-band metadata required.

---

## Carriers

| Carrier            | Details                                                                 |
|--------------------|-------------------------------------------------------------------------|
| **RGBA32 PNG**     | 3 payload bytes per pixel (R,G,B). Alpha = 255 for data, Alpha = 0 for padding. `FilterMode.Point`, no mipmaps, linear colour. |
| **Optical stream** | Sliding 3-byte RGB frames at configurable FPS for camera-to-screen / Li-Fi style transmission. |
| **256-glyph text** | Deterministic 1:1 byte → printable Unicode mapping. Lossless text-only transport. |

All three carriers are interchangeable and round-trip cleanly between Unity and the browser.

---

## Features

- Lossless PNG import/export with pixel inspection and Shannon entropy readout
- Asynchronous encryption / decryption with progress feedback
- Large payload support (hundreds of kilobytes)
- Zero backend — everything runs client-side

---

## Possible uses

- Air-gapped optical transmission experiments
- Authenticated game-save or ARG payload packaging inside textures
- Visual dead-drops (PNG that looks like noise but carries authenticated data)
- Spatial / AR colour signalling

---

## Licence

Copyright 2023–2026 Evernorth Software & Entertainment. All rights reserved.
