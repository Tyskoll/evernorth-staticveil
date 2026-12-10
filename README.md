# StaticVeil

**Authenticated visual & optical data carrier**

StaticVeil encrypts UTF-8 payloads with standard authenticated encryption (**AES-256-CTR + HMAC-SHA256**) and packs the resulting ciphertext into lossless RGBA32 images, sequential RGB optical streams, and deterministic 256-glyph text carriers.

Unity C# and browser (WebCrypto) implementations are bit-exact.

![StaticVeil v0.3 Interface](Screenshots/v0.2%20Interface.png)

**Live demo:** [evernorth.net/StaticVeil.html](https://evernorth.net/StaticVeil.html)  
(runs entirely in the browser, no backend)

---

## Cryptography

- **Key derivation**  
  PBKDF2-HMAC-SHA256, 310 000 iterations.  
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

### Quantum & AI cryptanalysis posture

StaticVeil relies exclusively on 256-bit symmetric cryptography with zero asymmetric key-exchange primitives:

- **Zero Shor's algorithm attack surface**  
  Shor's algorithm accelerates breaking public-key schemes built on integer factorization (RSA) or discrete logarithms (ECC, Diffie-Hellman). Because StaticVeil uses pure symmetric encryption and pre-shared passphrases, there is no public-key algebraic structure or mathematical trapdoor for Shor's algorithm to target.

- **Post-quantum margin against Grover's algorithm**  
  Grover's quantum search algorithm provides at most a quadratic (sqrt(N)) speedup over brute force on unstructured symmetric keys—reducing AES-256 and HMAC-SHA256 from 2^256 to 2^128 quantum operations, which remains computationally infeasible and meets NIST post-quantum symmetric security guidelines.

- **Resistance to AI & statistical distinguishers**  
  Unlike custom ciphers that can leak subtle bit correlations to neural distinguishers, AES-256-CTR produces ciphertext statistically indistinguishable from uniform random noise (~7.999 bits/byte Shannon entropy). Paired with Encrypt-then-MAC (`HMAC-SHA256` verified in constant time before decryption), automated fuzzers and oracle-probing models cannot query the decryption layer with modified carriers.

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
- Asynchronous encryption / decryption with progress feedback and optional pre-compression
- Large payload support — the 32-bit wire header supports up to ~4 GiB, while multi-megabyte payloads run smoothly in-memory with a 1,000-character DOM preview cap to prevent browser UI stalls (practical size is bounded by available device RAM and HTML5 Canvas texture limits)
- Zero backend — everything runs client-side

---

## Possible uses

- Air-gapped optical transmission experiments
- Authenticated game-save or ARG payload packaging inside textures
- Visual dead-drops (PNG that looks like noise but carries authenticated data)
- Spatial / AR colour signalling
- Other

---

## Licence

Copyright 2023–2026 Evernorth Software & Entertainment. All rights reserved.
