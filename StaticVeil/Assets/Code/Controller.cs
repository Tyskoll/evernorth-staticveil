using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Evernorth.StaticVeil.Core;
using Evernorth.StaticVeil.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VeilTexture = Evernorth.StaticVeil.Core.Texture;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Evernorth.StaticVeil
{
    public sealed class Controller : MonoBehaviour, IPointerMoveHandler
    {
        private const int MaxInlineTmpChars = 8192;
        private const int MaxISeedPreviewChars = 160;

        [Header("Optional Branding")]
        public Sprite FooterLogo;

        [Header("Baked Workstation UI")]
        [SerializeField] private UIRefs _ui;

        private IOServer _ioServer;

        private byte[] _lastCipherBytes = Array.Empty<byte>();
        private byte[] _lastIv = Array.Empty<byte>();
        private byte[] _lastMacTag = Array.Empty<byte>();
        private byte[] _lastISeed = Array.Empty<byte>();
        private string _fullSourcePayload = string.Empty;
        private string _fullDecryptedPayload = string.Empty;
        private string _cachedGlyphCiphertext = string.Empty;
        private bool _suppressInputCallback;
        private bool _glyphFieldDirty;
        private bool _streamDirty;
        private bool _isBusy;
        private Texture2D _carrierTexture;
        private Texture2D _streamSwatchTexture;
        private bool _isPassphraseHidden = true;
        private int _activeCarrierIndex;
        private string _lastEncryptedSourceText = string.Empty;

        public void SetBakedUIRefs(UIRefs refs, Sprite logo)
        {
            _ui = refs;
            if (logo != null) FooterLogo = logo;
        }

        private void Awake()
        {
            UIRefs.EnsureEventSystem();

            if (_ui == null || _ui.RootCanvas == null)
            {
                UnityEngine.Debug.LogError("[StaticVeil] Baked UIRefs are missing on Controller.");
                enabled = false;
                return;
            }

            if (FooterLogo != null && _ui.FooterLogoImage != null)
            {
                _ui.FooterLogoImage.sprite = FooterLogo;
                _ui.FooterLogoImage.color = Color.white;
                _ui.FooterLogoImage.preserveAspect = true;
            }

            EnsureSquareAspect(_ui.CarrierRawImage);
            EnsureSquareAspect(_ui.StreamRawImage);

            if (_ui.ProgressFillImage != null)
            {
                var fillR = _ui.ProgressFillImage.rectTransform;
                fillR.anchorMin = Vector2.zero;
                fillR.offsetMin = Vector2.zero;
                fillR.offsetMax = Vector2.zero;
            }

            _ioServer = GetComponent<IOServer>();
            if (_ioServer == null)
            {
                _ioServer = gameObject.AddComponent<IOServer>();
            }
            _ioServer.SetFps(15);

            _streamSwatchTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _streamSwatchTexture.filterMode = FilterMode.Point;
            _streamSwatchTexture.SetPixel(0, 0, new Color32(0x10, 0xB9, 0x81, 0xFF));
            _streamSwatchTexture.Apply();
            _ui.StreamRawImage.texture = _streamSwatchTexture;
            _ui.StreamRawImage.color = Color.white;

            BindEvents();
            ApplyCarrierMode(0);
            RefreshKeyModeBadge();

            SetSourcePayload("{\"node\":\"EVERNORTH-SV-01\",\"sector\":\"SUNBURY-VIC\",\"status\":\"NOMINAL\"}");
            SetProgress(0f, "READY");
        }

        private static void EnsureSquareAspect(RawImage rawImg)
        {
            if (rawImg == null) return;
            var fitter = rawImg.GetComponent<AspectRatioFitter>();
            if (fitter == null)
            {
                fitter = rawImg.gameObject.AddComponent<AspectRatioFitter>();
            }
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;
        }

        private void OnDestroy()
        {
            if (_carrierTexture != null) Destroy(_carrierTexture);
            if (_streamSwatchTexture != null) Destroy(_streamSwatchTexture);
        }

        private void BindEvents()
        {
            _ui.PassphraseInput.onValueChanged.AddListener(_ => RefreshKeyModeBadge());
            _ui.TogglePassphraseBtn.onClick.AddListener(TogglePassphraseVisibility);
            _ui.GenPassphraseBtn.onClick.AddListener(GenerateRandomPassphrase);

            _ui.CarrierPngBtn.onClick.AddListener(() => ApplyCarrierMode(0));
            _ui.CarrierGlyphBtn.onClick.AddListener(() => ApplyCarrierMode(1));
            _ui.CarrierOpticalBtn.onClick.AddListener(() => ApplyCarrierMode(2));

            _ui.EncryptBtn.onClick.AddListener(RunEncrypt);
            _ui.DecryptBtn.onClick.AddListener(RunDecrypt);

            _ui.PresetDropdown.onValueChanged.AddListener(ApplyPreset);
            _ui.LoadFileBtn.onClick.AddListener(LoadPayloadFromFile);
            _ui.InputPayloadField.onValueChanged.AddListener(val =>
            {
                if (_suppressInputCallback || _ui.InputPayloadField.readOnly) return;
                _fullSourcePayload = val ?? string.Empty;
                RefreshInputStats();
            });
            _ui.CopyInputBtn.onClick.AddListener(() => CopyToClipboard(_fullSourcePayload));
            _ui.ClearInputBtn.onClick.AddListener(() => SetSourcePayload(string.Empty));

            _ui.UploadPngBtn.onClick.AddListener(UploadCarrierPng);
            _ui.SavePngBtn.onClick.AddListener(SaveCarrierPng);
            _ui.CopyGlyphBtn.onClick.AddListener(() =>
            {
                if (_glyphFieldDirty) SyncGlyphField();
                CopyToClipboard(_cachedGlyphCiphertext);
            });

            _ui.PlayStreamBtn.onClick.AddListener(ToggleStreamPlayback);
            _ui.ResetStreamBtn.onClick.AddListener(ResetStreamPlayback);
            _ui.StreamFpsSlider.onValueChanged.AddListener(val =>
            {
                int fps = Mathf.RoundToInt(val);
                _ioServer.SetFps(fps);
                _ui.StreamFpsText.text = fps.ToString();
            });

            _ioServer.OnFrameChanged += HandleStreamFrameChanged;

            _ui.CompareBtn.onClick.AddListener(RunComparison);
            _ui.CopyOutputBtn.onClick.AddListener(() => CopyToClipboard(_fullDecryptedPayload));

            _ui.OpenSpecsBtn.onClick.AddListener(() => _ui.SpecsModalPanel.SetActive(true));
            _ui.CloseSpecsBtn.onClick.AddListener(() => _ui.SpecsModalPanel.SetActive(false));
        }

        private void SetSourcePayload(string fullText)
        {
            _fullSourcePayload = fullText ?? string.Empty;
            _suppressInputCallback = true;
            try
            {
                bool isLarge = _fullSourcePayload.Length > MaxInlineTmpChars;
                _ui.InputPayloadField.readOnly = isLarge;
                if (isLarge)
                {
                    _ui.InputPayloadField.text =
                        $"[LARGE SOURCE PAYLOAD: {_fullSourcePayload.Length:N0} CHARS - FULL FILE HELD IN MEMORY (CLICK CLEAR TO EDIT)]\n\n" +
                        _fullSourcePayload.Substring(0, MaxInlineTmpChars) + "...";
                }
                else
                {
                    _ui.InputPayloadField.text = _fullSourcePayload;
                }
            }
            finally
            {
                _suppressInputCallback = false;
            }
            RefreshInputStats();
        }

        private void SetDecryptedPayload(string fullText)
        {
            _fullDecryptedPayload = fullText ?? string.Empty;
            if (_fullDecryptedPayload.Length > MaxInlineTmpChars)
            {
                _ui.DecryptedOutputField.text =
                    $"[LARGE DECRYPTED PAYLOAD: {_fullDecryptedPayload.Length:N0} CHARS - USE COPY FOR FULL OUTPUT]\n\n" +
                    _fullDecryptedPayload.Substring(0, MaxInlineTmpChars) + "...";
            }
            else
            {
                _ui.DecryptedOutputField.text = _fullDecryptedPayload;
            }
        }

        private void TogglePassphraseVisibility()
        {
            _isPassphraseHidden = !_isPassphraseHidden;
            _ui.PassphraseInput.contentType = _isPassphraseHidden
                ? TMPro.TMP_InputField.ContentType.Password
                : TMPro.TMP_InputField.ContentType.Standard;
            _ui.TogglePassphraseBtn.GetComponentInChildren<TMPro.TMP_Text>().text = _isPassphraseHidden ? "Show" : "Hide";
            _ui.PassphraseInput.ForceLabelUpdate();
        }

        private void GenerateRandomPassphrase()
        {
            byte[] buf = new byte[18];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(buf);
            }
            _isPassphraseHidden = false;
            _ui.PassphraseInput.contentType = TMPro.TMP_InputField.ContentType.Standard;
            _ui.TogglePassphraseBtn.GetComponentInChildren<TMPro.TMP_Text>().text = "Hide";
            _ui.PassphraseInput.text = Convert.ToBase64String(buf);
            RefreshKeyModeBadge();
        }

        private void RefreshKeyModeBadge()
        {
            bool hasKey = !string.IsNullOrEmpty(_ui.PassphraseInput.text);
            _ui.EntropyModeBadge.text = hasKey
                ? "AES-256-CTR + HMAC-SHA256"
                : "EPHEMERAL CSPRNG (NON-DECRYPTABLE)";
            _ui.EntropyModeBadge.color = hasKey
                ? new Color32(0x38, 0xBD, 0xF8, 0xFF)
                : new Color32(0xF5, 0x9E, 0x0B, 0xFF);
        }

        private void ApplyCarrierMode(int index)
        {
            _activeCarrierIndex = index;
            _ui.PixelStagePanel.SetActive(index == 0);
            _ui.GlyphStagePanel.SetActive(index == 1);
            _ui.StreamStagePanel.SetActive(index == 2);

            StyleSegmentButton(_ui.CarrierPngBtn, index == 0);
            StyleSegmentButton(_ui.CarrierGlyphBtn, index == 1);
            StyleSegmentButton(_ui.CarrierOpticalBtn, index == 2);

            if (index == 1 && _glyphFieldDirty)
            {
                SyncGlyphField();
            }
            else if (index == 2 && _streamDirty)
            {
                _streamDirty = false;
                _ioServer.LoadStream(_lastCipherBytes);
            }
        }

        private void SyncGlyphField()
        {
            _glyphFieldDirty = false;
            if (string.IsNullOrEmpty(_cachedGlyphCiphertext))
            {
                _ui.GlyphTextField.text = string.Empty;
                return;
            }

            if (_cachedGlyphCiphertext.Length > MaxInlineTmpChars)
            {
                _ui.GlyphTextField.readOnly = true;
                _ui.GlyphTextField.text =
                    $"[LARGE GLYPH PAYLOAD: {_cachedGlyphCiphertext.Length:N0} CHARS - USE COPY CIPHERTEXT]\n\n" +
                    _cachedGlyphCiphertext.Substring(0, MaxInlineTmpChars) + "...";
            }
            else
            {
                _ui.GlyphTextField.readOnly = false;
                _ui.GlyphTextField.text = _cachedGlyphCiphertext;
            }
        }

        private static void StyleSegmentButton(UnityEngine.UI.Button btn, bool active)
        {
            btn.GetComponent<UnityEngine.UI.Image>().color = active
                ? new Color32(0x1D, 0x24, 0x30, 0xFF)
                : new Color32(0x16, 0x1B, 0x24, 0xFF);
            btn.GetComponentInChildren<TMPro.TMP_Text>().color = active
                ? new Color32(0xE2, 0xE8, 0xF0, 0xFF)
                : new Color32(0x94, 0xA3, 0xB8, 0xFF);
        }

        private void ApplyPreset(int index)
        {
            switch (index)
            {
                case 1:
                    var aliceAsset = Resources.Load<TextAsset>("cantrbry_plus/alice29");
                    if (aliceAsset != null)
                    {
                        SetSourcePayload(aliceAsset.text);
                        SetProgress(1f, "LOADED alice29.txt");
                    }
                    else
                    {
                        string diskAlice = Path.Combine(Application.dataPath, "Resources", "cantrbry_plus", "alice29.txt");
                        if (File.Exists(diskAlice))
                        {
                            SetSourcePayload(File.ReadAllText(diskAlice, Encoding.UTF8));
                            SetProgress(1f, "LOADED alice29.txt");
                        }
                        else
                        {
                            SetSourcePayload("Alice was beginning to get very tired of sitting by her sister on the bank...");
                            SetProgress(0.5f, "ALICE FALLBACK LOADED");
                        }
                    }
                    break;
                case 2:
                    SetSourcePayload(new string('A', 2048));
                    break;
                case 3:
                    SetSourcePayload("{\"node\":\"EVERNORTH-SV-01\",\"sector\":\"SUNBURY-VIC\",\"status\":\"NOMINAL\"}");
                    break;
                case 4:
                    SetSourcePayload("-37.5786, 144.7279 // SECTOR-RAUDRHEIM // VECTOR-09");
                    break;
            }
        }

        private void LoadPayloadFromFile()
        {
            if (_isBusy) return;
            StartCoroutine(LoadPayloadFromFileRoutine());
        }

        private IEnumerator LoadPayloadFromFileRoutine()
        {
            _isBusy = true;
            try
            {
                SetProgress(0.15f, "SELECTING FILE...");
                yield return null;

#if UNITY_EDITOR
                string path = EditorUtility.OpenFilePanel("Load Source Payload", Application.dataPath, "txt,md,json,csv,log");
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    SetProgress(0f, "NO FILE SELECTED");
                    yield break;
                }

                SetProgress(0.55f, "READING PAYLOAD...");
                yield return null;

                string content = File.ReadAllText(path, Encoding.UTF8);
                SetSourcePayload(content);
                SetProgress(1f, $"LOADED {Path.GetFileName(path)}");
#else
                var asset = Resources.Load<TextAsset>("cantrbry_plus/alice29");
                if (asset != null)
                {
                    SetSourcePayload(asset.text);
                    SetProgress(1f, "LOADED alice29.txt");
                }
                else
                {
                    SetProgress(0f, "NO BUNDLED PAYLOAD FOUND");
                }
#endif
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void RefreshInputStats()
        {
            string text = _fullSourcePayload ?? string.Empty;
            int chars = text.Length;
            int bytes = Encoding.UTF8.GetByteCount(text);
            int utf8Ext = 0;
            foreach (char c in text)
            {
                if (c > 127) utf8Ext++;
            }
            _ui.InputStatsText.text = $"CHARS: {chars} | BYTES: {bytes} | UTF-8 EXT: {utf8Ext}";
        }

        private void RunEncrypt()
        {
            if (_isBusy) return;
            StartCoroutine(RunEncryptRoutine());
        }

        private IEnumerator RunEncryptRoutine()
        {
            _isBusy = true;
            try
            {
                var sw = Stopwatch.StartNew();
                string source = _fullSourcePayload ?? string.Empty;
                _lastEncryptedSourceText = source;

                SetProgress(0.25f, "1/3 ENCRYPTING...");
                yield return null;

                var enc = Encrypt.EncryptPayload(source, _ui.PassphraseInput.text);
                _lastCipherBytes = enc.CipherBytes;
                _lastIv = enc.IV;
                _lastMacTag = enc.MacTag;
                _lastISeed = enc.ISeed;
                _cachedGlyphCiphertext = enc.GlyphCiphertext ?? string.Empty;
                _glyphFieldDirty = true;
                _streamDirty = true;

                SetProgress(0.65f, "2/3 BUILDING PNG...");
                yield return null;

                if (_carrierTexture != null) Destroy(_carrierTexture);
                var carrier = VeilTexture.BuildCarrierTexture(enc.FramedCarrierBytes);
                _carrierTexture = carrier.Texture;
                _ui.CarrierRawImage.texture = _carrierTexture;
                _ui.CarrierRawImage.color = Color.white;

                _ui.GlyphLenText.text = $"GLYPH LEN: {_cachedGlyphCiphertext.Length:N0}";
                if (_activeCarrierIndex == 1)
                {
                    SyncGlyphField();
                }
                else if (_activeCarrierIndex == 2)
                {
                    SetProgress(0.85f, "3/3 LOADING STREAM...");
                    yield return null;
                    _streamDirty = false;
                    _ioServer.LoadStream(_lastCipherBytes);
                }

                UpdateSeedReadout();

                _ui.GridStatText.text = $"GRID\n{carrier.GridSize} \u00D7 {carrier.GridSize} px";
                _ui.UniqueVoxelsStatText.text = $"VOXELS\n{carrier.UniqueVoxels} / {carrier.GridSize * carrier.GridSize}";
                _ui.EntropyStatText.text = $"ENTROPY\n{carrier.ShannonEntropy:F3} bits";

                sw.Stop();
                _ui.LatencyText.text = $"LATENCY: {sw.Elapsed.TotalMilliseconds:F1} ms";
                SetProgress(1f, "ENCRYPTED");
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void UpdateSeedReadout()
        {
            if (_lastISeed != null && _lastISeed.Length > 0)
            {
                string fullHex = Encrypt.BytesToHex(_lastISeed);
                _ui.ISeedHexField.text = fullHex.Length > MaxISeedPreviewChars
                    ? $"{fullHex.Substring(0, MaxISeedPreviewChars)}... ({_lastISeed.Length:N0} bytes)"
                    : fullHex;
            }

            if (_lastIv != null && _lastIv.Length >= 3)
            {
                _ui.IvReadoutText.text = $"IV: [0x{_lastIv[0]:X2}, 0x{_lastIv[1]:X2}, 0x{_lastIv[2]:X2}]";
            }
        }

        private void RunDecrypt()
        {
            if (_isBusy) return;
            StartCoroutine(RunDecryptRoutine());
        }

        private IEnumerator RunDecryptRoutine()
        {
            _isBusy = true;
            try
            {
                var sw = Stopwatch.StartNew();
                DecryptResult result;

                string activeGlyphs = _ui.GlyphTextField != null && !_ui.GlyphTextField.readOnly
                    ? _ui.GlyphTextField.text
                    : _cachedGlyphCiphertext;

                if (_activeCarrierIndex == 1 && !string.IsNullOrWhiteSpace(activeGlyphs))
                {
                    SetProgress(0.25f, "1/3 DECODING GLYPHS...");
                    yield return null;

                    SetProgress(0.60f, "2/3 VERIFYING MAC & DECRYPTING...");
                    yield return null;

                    result = Decrypt.DecryptFromGlyphText(activeGlyphs, _ui.PassphraseInput.text);
                    if (result.ExtractedIv != null && result.ExtractedIv.Length >= Encrypt.IvLength)
                    {
                        _lastIv = result.ExtractedIv;
                        _lastMacTag = result.ExtractedMacTag;
                        _lastCipherBytes = result.ExtractedCipherBytes;
                        UpdateSeedReadout();
                    }
                }
                else
                {
                    SetProgress(0.25f, "1/3 READING CARRIER...");
                    yield return null;

                    byte[] sourceCipher = _lastCipherBytes;
                    byte[] sourceIv = _lastIv;
                    byte[] sourceMac = _lastMacTag;

                    if ((sourceCipher == null || sourceCipher.Length == 0) && _carrierTexture != null)
                    {
                        var decoded = VeilTexture.DecodeCarrierTexture(_carrierTexture);
                        sourceCipher = decoded.ExtractedCipherBytes;
                        sourceIv = decoded.ExtractedIv;
                        sourceMac = decoded.ExtractedMacTag;
                    }

                    SetProgress(0.60f, "2/3 VERIFYING MAC & DECRYPTING...");
                    yield return null;

                    result = Decrypt.DecryptAuthenticated(sourceCipher, sourceIv, sourceMac, _ui.PassphraseInput.text);
                }

                SetProgress(0.85f, "3/3 FINALIZING...");
                yield return null;

                if (!result.Success)
                {
                    SetDecryptedPayload(string.Empty);
                    _ui.OutputStatsText.text = $"AUTH FAILED | {result.Diagnostic}";
                    _ui.IntegrityBadgeText.text = "AUTH TAG MISMATCH";
                    _ui.IntegrityBadgeText.color = new Color32(0xF4, 0x3F, 0x5E, 0xFF);
                    sw.Stop();
                    _ui.LatencyText.text = $"LATENCY: {sw.Elapsed.TotalMilliseconds:F1} ms";
                    SetProgress(0f, result.Diagnostic);
                    yield break;
                }

                SetDecryptedPayload(result.Plaintext);
                RunComparison();

                sw.Stop();
                _ui.LatencyText.text = $"LATENCY: {sw.Elapsed.TotalMilliseconds:F1} ms";
                SetProgress(1f, result.Diagnostic);
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void RunComparison()
        {
            string actual = _fullDecryptedPayload ?? string.Empty;
            string expected = _lastEncryptedSourceText;

            int outChars = actual.Length;

            if (string.IsNullOrEmpty(expected))
            {
                _ui.OutputStatsText.text = $"OUT CHARS: {outChars} | EXTERNAL CARRIER";
                _ui.IntegrityBadgeText.text = "DECRYPTED (NO LOCAL SOURCE)";
                _ui.IntegrityBadgeText.color = new Color32(0x38, 0xBD, 0xF8, 0xFF);
                return;
            }

            bool exact = string.Equals(actual, expected, StringComparison.Ordinal);

            string normActual = actual.Replace("\r\n", "\n").Replace('\r', '\n');
            string normExpected = expected.Replace("\r\n", "\n").Replace('\r', '\n');
            bool lineEndingDiffOnly = !exact && string.Equals(normActual, normExpected, StringComparison.Ordinal);

            if (exact)
            {
                _ui.OutputStatsText.text = $"OUT CHARS: {outChars} | ROUND-TRIP: 100% MATCH";
                _ui.IntegrityBadgeText.text = "100% BIT-EXACT MATCH";
                _ui.IntegrityBadgeText.color = new Color32(0x10, 0xB9, 0x81, 0xFF);
            }
            else if (lineEndingDiffOnly)
            {
                _ui.OutputStatsText.text = $"OUT CHARS: {outChars} (EXP {expected.Length}) | CRLF/LF DIFF";
                _ui.IntegrityBadgeText.text = "LINE-ENDING DIFF (CRLF/LF)";
                _ui.IntegrityBadgeText.color = new Color32(0xF5, 0x9E, 0x0B, 0xFF);
            }
            else
            {
                _ui.OutputStatsText.text = $"OUT CHARS: {outChars} (EXP {expected.Length}) | DIFF";
                _ui.IntegrityBadgeText.text = "MISMATCH / SOURCE DIFF";
                _ui.IntegrityBadgeText.color = new Color32(0xF4, 0x3F, 0x5E, 0xFF);
            }
        }

        private void UploadCarrierPng()
        {
            if (_isBusy) return;
            StartCoroutine(UploadCarrierPngRoutine());
        }

        private IEnumerator UploadCarrierPngRoutine()
        {
            _isBusy = true;
            try
            {
                SetProgress(0.15f, "SELECTING PNG...");
                yield return null;

                string path = null;
#if UNITY_EDITOR
                path = EditorUtility.OpenFilePanel("Upload Encrypted Carrier PNG", Application.persistentDataPath, "png");
#else
                path = Path.Combine(Application.persistentDataPath, "StaticVeil_Carrier.png");
#endif
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    SetProgress(0f, "NO PNG SELECTED");
                    yield break;
                }

                SetProgress(0.5f, "DECODING CARRIER PNG...");
                yield return null;

                var loaded = VeilTexture.LoadPng(path);
                if (loaded == null)
                {
                    SetProgress(0f, "FAILED TO LOAD PNG");
                    yield break;
                }

                if (_carrierTexture != null) Destroy(_carrierTexture);
                _carrierTexture = loaded;
                _ui.CarrierRawImage.texture = _carrierTexture;
                _ui.CarrierRawImage.color = Color.white;

                var decoded = VeilTexture.DecodeCarrierTexture(_carrierTexture);
                if (decoded.ExtractedIv != null && decoded.ExtractedIv.Length >= Encrypt.IvLength)
                {
                    _lastIv = decoded.ExtractedIv;
                }
                _lastMacTag = decoded.ExtractedMacTag;
                _lastCipherBytes = decoded.ExtractedCipherBytes;
                _lastEncryptedSourceText = string.Empty;
                _streamDirty = true;
                UpdateSeedReadout();

                _ui.GridStatText.text = $"GRID\n{decoded.GridSize} \u00D7 {decoded.GridSize} px";
                _ui.UniqueVoxelsStatText.text = $"VOXELS\n{decoded.UniqueVoxels} / {decoded.GridSize * decoded.GridSize}";
                _ui.EntropyStatText.text = $"ENTROPY\n{decoded.ShannonEntropy:F3} bits";
                ApplyCarrierMode(0);
                SetProgress(1f, $"LOADED {Path.GetFileName(path)}");
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void SaveCarrierPng()
        {
            if (_carrierTexture == null)
            {
                SetProgress(0f, "NO CARRIER TEXTURE TO SAVE");
                return;
            }
            if (_isBusy) return;
            StartCoroutine(SaveCarrierPngRoutine());
        }

        private IEnumerator SaveCarrierPngRoutine()
        {
            _isBusy = true;
            try
            {
                yield return null;

                string path = null;
#if UNITY_EDITOR
                path = EditorUtility.SaveFilePanel("Save Encrypted Carrier PNG", Application.persistentDataPath, "StaticVeil_Carrier.png", "png");
#else
                path = Path.Combine(Application.persistentDataPath, "StaticVeil_Carrier.png");
#endif
                if (string.IsNullOrEmpty(path))
                {
                    SetProgress(0f, "SAVE CANCELLED");
                    yield break;
                }

                bool ok = VeilTexture.SavePng(_carrierTexture, path);
                SetProgress(ok ? 1f : 0f, ok ? $"SAVED {Path.GetFileName(path)}" : "SAVE FAILED");
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void ToggleStreamPlayback()
        {
            _ioServer.TogglePlay();
            _ui.PlayStreamBtn.GetComponentInChildren<TMPro.TMP_Text>().text = _ioServer.IsPlaying ? "Pause Stream" : "Play Stream";
        }

        private void ResetStreamPlayback()
        {
            _ioServer.ResetStream();
            _ui.PlayStreamBtn.GetComponentInChildren<TMPro.TMP_Text>().text = "Play Stream";
        }

        private void HandleStreamFrameChanged(int currentFrame, int totalFrames, Color32 color, string hex)
        {
            _streamSwatchTexture.SetPixel(0, 0, color);
            _streamSwatchTexture.Apply(false, false);
            _ui.StreamHexLabel.text = hex;
            _ui.StreamTelemetryText.text = $"FRAME {currentFrame} / {totalFrames} \u2022 RGB({color.r}, {color.g}, {color.b})";
            if (!_ioServer.IsPlaying)
            {
                _ui.PlayStreamBtn.GetComponentInChildren<TMPro.TMP_Text>().text = "Play Stream";
            }
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            if (_carrierTexture == null || !_ui.PixelStagePanel.activeInHierarchy) return;

            var rectTransform = _ui.CarrierRawImage.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
            {
                return;
            }

            Rect rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f) return;

            float u = (localPt.x - rect.x) / rect.width;
            float v = (localPt.y - rect.y) / rect.height;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return;

            int px = Mathf.Clamp(Mathf.FloorToInt(u * _carrierTexture.width), 0, _carrierTexture.width - 1);
            int topDownPy = Mathf.Clamp(Mathf.FloorToInt((1f - v) * _carrierTexture.height), 0, _carrierTexture.height - 1);
            int unityPy = (_carrierTexture.height - 1) - topDownPy;

            Color32 c = _carrierTexture.GetPixel(px, unityPy);
            string kind = c.a > 0 ? "PAYLOAD" : "PADDING (A=0)";
            _ui.PixelInspectorText.text = $"XY: ({px}, {topDownPy}) | RGBA({c.r}, {c.g}, {c.b}, {c.a}) | {kind}";
        }

        private void SetProgress(float normalized, string status)
        {
            float clamped = Mathf.Clamp01(normalized);
            var fillR = _ui.ProgressFillImage.rectTransform;
            fillR.anchorMax = new Vector2(clamped, 1f);
            _ui.ProgressText.text = $"{Mathf.RoundToInt(clamped * 100f)}%";
            _ui.StatusText.text = status;
        }

        private static void CopyToClipboard(string value)
        {
            GUIUtility.systemCopyBuffer = value ?? string.Empty;
        }
    }
}