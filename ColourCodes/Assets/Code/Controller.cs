using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Evernorth.ColourCodes
{
    public class Controller : MonoBehaviour
    {
        // Classes
        public Encrypt encrypt;
        public Decrypt decrypt;
        public IOServer ioServer;
        public Texture texture;
        public Tokenize tokenize;

        // Rendering
        public Image imagePixelCode;
        public Image imageColorStream;
        public Color32 currentColor;

        // Helpers
        public bool isEncrypting;
        public bool isEncrypted;
        public bool isDecrypted;
        public bool hasData;
        public bool bCasting;
        public bool endOfStream;
        public bool sentData;
        public bool isDecrypting;
        public bool compareMatch;
        public float ticker;

        // UI
        public TMP_InputField inputEncryptPassphrase;
        public TMP_InputField inputDecryptPassphrase;
        public TMP_Text textShiftSeed;
        public TMP_InputField textInput;
        public TMP_InputField textOutput;
        public TMP_Text textValidate;
        public TMP_Text textFileLength;

        public Button btn_encrypt;
        public Button btn_send;
        public Button btn_decrypt;
        public Button btn_strCompare;
        public Button btn_uploadPng;
        public Button btn_savePng;

        public Toggle tgl_isString;
        public Toggle tgl_isVector3;
        public Toggle tgl_isRendering;
        public Toggle tgl_isTexturing;

        bool runOnce = false;
        private string _activePassphrase = null;
        private volatile bool _seedTextDirty = false;
        private Texture2D _uploadedTexture = null;

        public float decryptValue;
        public Slider slider_DecryptPercentage;
        public TMP_Text decryptPercentage_txt;
        public Image sliderDecryptFillImage;
        private IEnumerator decryptProgressBar;

        public float encryptValue;
        public Slider slider_EncryptPercentage;
        public TMP_Text encryptPercentage_txt;
        public Image sliderEncryptFillImage;
        private IEnumerator encryptProgressBar;

        public bool isString = true;
        public bool isVector3 = false;
        public bool isTexturing = true;
        public bool isRendering = false;

        void Start()
        {
            SetToggles();
            LoadResource();

            string initialPassphrase = inputEncryptPassphrase != null ? inputEncryptPassphrase.text : null;
            InitializeCryptoSession(initialPassphrase);
        }

        /// <summary>
        /// Initializes (or rebuilds) Encrypt, IOServer, and Decrypt using either a passphrase
        /// (deterministic PBKDF2 + AES-CTR mode) or hardware entropy when passphrase is empty.
        /// </summary>
        public void InitializeCryptoSession(string passphrase)
        {
            _activePassphrase = passphrase;

            encrypt = new Encrypt(passphrase);
            Dictionary<Vector3Int, char> colorToCharKey = SwapKeyPair1();

            ioServer = new IOServer(imageColorStream);
            ioServer.iSeed = encrypt.iSeed;

            decrypt = new Decrypt(ioServer, colorToCharKey, encrypt.charactersS);
            decrypt.iSeed = encrypt.iSeed;
            decrypt.Utf8EscapeVec = encrypt.Utf8EscapeVec;
            decrypt.ColorToByteKey = BuildColorToByteMap(encrypt.ByteToColorKey);

            // Defer TMP_Text assignment to Update() so InitializeCryptoSession is 100% thread-safe
            _seedTextDirty = true;
        }

        Dictionary<Vector3Int, byte> BuildColorToByteMap(Vector3Int[] byteToColorKey)
        {
            Dictionary<Vector3Int, byte> map = new Dictionary<Vector3Int, byte>(256);
            if (byteToColorKey == null)
                return map;

            for (int b = 0; b < byteToColorKey.Length; b++)
            {
                map[byteToColorKey[b]] = (byte)b;
            }
            return map;
        }

        Dictionary<Vector3Int, char> SwapKeyPair1()
        {
            Dictionary<Vector3Int, char> colorToCharKey = new Dictionary<Vector3Int, char>();

            foreach (KeyValuePair<char, Vector3Int> pair in encrypt.CharToColorKey)
            {
                colorToCharKey.Add(pair.Value, pair.Key);
            }

            return colorToCharKey;
        }

        public void LoadResource()
        {
            string path = @"Assets/Resources/cantrbry_plus/alice29.txt";
            if (!File.Exists(path))
                return;

            using (StreamReader reader = new StreamReader(path, System.Text.Encoding.UTF8))
            {
                Debug.Log($"FileLength: {reader.BaseStream.Length}");
                textInput.text = reader.ReadToEnd();
            }
        }

        public void WriteToFile()
        {
            string dir = Path.Combine(Application.persistentDataPath, "TextOutput");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "eStringOut.txt");

            File.WriteAllText(path, encrypt.eStringData, System.Text.Encoding.UTF8);
            Debug.Log($"Saved encrypted string to: {path}");
        }

        #region PNG Upload & Export

        /// <summary>
        /// Wire this method to your UI "Upload PNG" Button OnClick() event.
        /// Loads the PNG into the preview and enables the Decrypt button without auto-decrypting.
        /// </summary>
        public void OnUploadPngButtonClicked()
        {
            string filePath = OpenPngFileDialog();
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return;

            LoadPng(filePath);
        }

        /// <summary>
        /// Optional: Wire this to a "Save PNG" button to export the active encrypted texture cleanly.
        /// </summary>
        public void OnSavePngButtonClicked()
        {
            if (texture == null || texture.texture == null)
            {
                Debug.LogWarning("No encrypted Texture2D generated yet.");
                return;
            }

            string savePath = SavePngFileDialog();
            if (string.IsNullOrEmpty(savePath))
                return;

            texture.Save_Texture2D(texture.texture, savePath);
            Debug.Log($"Saved lossless encrypted PNG to: {savePath}");
        }

        private string OpenPngFileDialog()
        {
#if UNITY_EDITOR
            return EditorUtility.OpenFilePanel("Select Encrypted PNG", "", "png");
#else
            // For standalone Windows/macOS builds, plug in StandaloneFileBrowser (SFB) here if installed:
            // var paths = SFB.StandaloneFileBrowser.OpenFilePanel("Select Encrypted PNG", "", "png", false);
            // return paths.Length > 0 ? paths[0] : string.Empty;
            string fallback = Path.Combine(Application.persistentDataPath, "out.png");
            Debug.LogWarning($"No runtime file dialog linked; checking fallback path: {fallback}");
            return fallback;
#endif
        }

        private string SavePngFileDialog()
        {
#if UNITY_EDITOR
            return EditorUtility.SaveFilePanel("Save Encrypted PNG", "", "encrypted_payload", "png");
#else
            return Path.Combine(Application.persistentDataPath, "out.png");
#endif
        }

        /// <summary>
        /// Loads a lossless PNG from disk without sRGB gamma distortion, displays it in the UI preview,
        /// and readies the Decrypt button so the user can enter their passphrase before decrypting.
        /// </summary>
        public void LoadPng(string filePath)
        {
            byte[] pngBytes = File.ReadAllBytes(filePath);

            // CRITICAL: linear = true and mipChain = false prevent Unity from modifying exact RGB bytes
            Texture2D loadedTex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: true);
            loadedTex.filterMode = FilterMode.Point;

            if (!loadedTex.LoadImage(pngBytes, markNonReadable: false))
            {
                Debug.LogError("Failed to decode PNG bytes into Texture2D.");
                return;
            }

            _uploadedTexture = loadedTex;

            // Display uploaded texture in UI preview
            if (imagePixelCode != null)
            {
                imagePixelCode.rectTransform.sizeDelta = new Vector2(loadedTex.width, loadedTex.height);
                imagePixelCode.material.SetTexture("_BaseMap", loadedTex);
                imagePixelCode.color = Color.white;
            }

            // Configure state for texture decryption and wait for user to click Decrypt
            isString = false;
            isVector3 = true;
            isTexturing = true;
            isRendering = false;
            decrypt.isString = false;
            decrypt.isDecrypted = false;
            ioServer.endOfStream = true;

            if (btn_decrypt != null)
                btn_decrypt.interactable = true;

            Debug.Log($"Loaded PNG ({loadedTex.width}x{loadedTex.height}). Enter passphrase and click Decrypt.");
        }

        #endregion

        #region Tokenizer

        public void BuildTokens()
        {
            tokenize = new Tokenize(textInput.text);
            tokenize.BuildTokenList();
        }

        #endregion

        #region UI
        public void SetToggles()
        {
            isString = false;
            isVector3 = true;
            isTexturing = true;
            isRendering = false;

            tgl_isString.interactable = true;
            tgl_isVector3.interactable = true;
            tgl_isRendering.interactable = true;
            tgl_isTexturing.interactable = true;
        }

        public void RenderToggle()
        {
            isRendering = true;
            tgl_isTexturing.isOn = false;
            isTexturing = false;
        }

        public void TextureToggle()
        {
            isTexturing = true;
            tgl_isRendering.isOn = false;
            isRendering = false;
        }

        public void StringToggle()
        {
            tgl_isRendering.interactable = false;
            tgl_isRendering.isOn = false;
            isRendering = false;
            tgl_isTexturing.interactable = false;
            tgl_isTexturing.isOn = false;
            isTexturing = false;

            isString = true;
            isVector3 = false;
        }

        public void Vector3Toggle()
        {
            tgl_isRendering.interactable = true;
            tgl_isTexturing.interactable = true;

            isVector3 = true;
            isString = false;
        }

        public void UpdateFileDataUI()
        {
            if (isString)
            {
                textFileLength.text =
                    $"NoE File Length: {encrypt.stringData.Length.ToString("#,#")}\n" +
                    $"E String Length: {encrypt.eStringData.Length.ToString("#,#")}\n" +
                    $"Unique Values:    {encrypt.uniqueValueCount.ToString("#,#")}";
            }
            else
            {
                textFileLength.text =
                    $"File Length:      {encrypt.stringData.Length.ToString("#,#")}\n" +
                    $"Unique Values:    {encrypt.uniqueValueCount.ToString("#,#")}";
            }
        }

        public void EncryptData()
        {
            string encryptPass = inputEncryptPassphrase != null ? inputEncryptPassphrase.text : null;

            if (!hasData && !endOfStream && (encrypt == null || !encrypt.isEncrypting))
            {
                string rawInput = textInput.text;
                bool stringMode = isString;

                // Clear stale textures/state before starting a fresh encryption cycle
                _uploadedTexture = null;
                runOnce = false;
                sentData = false;
                if (encrypt != null)
                {
                    encrypt.isEncrypted = false;
                    encrypt.isEncrypting = true;
                }
                if (decrypt != null)
                {
                    decrypt.isDecrypted = false;
                    decrypt.isDecrypting = false;
                }
                if (btn_encrypt != null)
                    btn_encrypt.interactable = false;

                Thread t1 = new Thread(() =>
                {
                    if (string.IsNullOrEmpty(encryptPass) || encryptPass != _activePassphrase || encrypt == null)
                    {
                        InitializeCryptoSession(encryptPass);
                    }
                    encrypt.isString = stringMode;
                    encrypt.stringData = rawInput;
                    encrypt.EncryptStart();
                });
                t1.IsBackground = true;
                t1.Start();

                if (encryptProgressBar != null)
                    StopCoroutine(encryptProgressBar);

                encryptProgressBar = EncryptProgressBar();
                StartCoroutine(encryptProgressBar);
            }
        }

        public void SendData()
        {
            if (encrypt == null || !encrypt.isEncrypted)
                return;

            ioServer.iSeed = encrypt.iSeed;
            if (textOutput != null && !string.IsNullOrEmpty(encrypt.eStringData))
                textOutput.text = encrypt.eStringData;

            if (!isString && !hasData && !endOfStream)
            {
                if (isTexturing)
                {
                    ioServer.ReceiveData(encrypt.eV3Data);
                    texture = new Texture(imagePixelCode, ioServer.dataStream);
                    sentData = true;

                    Texture2D newTexture = texture.CreateTexture();
                    if (imagePixelCode != null)
                    {
                        imagePixelCode.material.SetTexture("_BaseMap", newTexture);
                        imagePixelCode.color = Color.white;
                    }
                }
                else
                {
                    ioServer.ReceiveData(encrypt.eV3Data);
                    sentData = true;
                }
            }

            if (isString && !hasData && !endOfStream)
            {
                ioServer.ReceiveSData(encrypt.eStringData);
                sentData = true;
            }
        }

        public void DecryptData()
        {
            string decryptPass = inputDecryptPassphrase != null ? inputDecryptPassphrase.text : null;
            bool stringMode = isString;

            // Reset decryption flags synchronously on Main Thread before spawning worker thread
            decrypt.isDecrypted = false;
            decrypt.isDecrypting = true;
            if (btn_decrypt != null)
                btn_decrypt.interactable = false;

            // Read Texture2D or IOServer buffers on Main Thread before starting background worker
            Vector3Int[] pixelVectors = null;
            Vector3Int[] streamClone = null;
            string sStream = null;

            if (!stringMode)
            {
                Texture2D sourceTex = _uploadedTexture != null
                    ? _uploadedTexture
                    : (texture != null ? texture.texture : null);

                if (isTexturing && sourceTex != null)
                    pixelVectors = decrypt.GetPixel(sourceTex);
                else if (ioServer.dataStream != null)
                    streamClone = (Vector3Int[])ioServer.dataStream.Clone();
            }
            else
            {
                sStream = !string.IsNullOrEmpty(ioServer.sDataStream)
                    ? ioServer.sDataStream
                    : (textOutput != null ? textOutput.text : string.Empty);
            }

            Thread t2 = new Thread(() =>
            {
                // Only rebuild keys if a non-empty passphrase was entered and differs from the active session;
                // if left empty, preserve the active session keys (supports ephemeral HardwareEntropySource round-trips).
                if (!string.IsNullOrEmpty(decryptPass) && decryptPass != _activePassphrase)
                {
                    _activePassphrase = decryptPass;
                    decrypt.InitializeWithPassphrase(decryptPass);
                }

                if (!stringMode)
                {
                    decrypt.isString = false;
                    decrypt.ReceiveData(pixelVectors ?? streamClone);
                }
                else
                {
                    decrypt.isString = true;
                    decrypt.ReceiveSData(sStream);
                }

                decrypt.DecryptStart();
            });
            t2.IsBackground = true;
            t2.Start();

            if (decryptProgressBar != null)
                StopCoroutine(decryptProgressBar);

            decryptProgressBar = DecryptProgressBar();
            StartCoroutine(decryptProgressBar);
        }

        public void Validate()
        {
            string i = textInput.text;
            string o = textOutput.text;

            compareMatch = string.Equals(i, o);

            if (compareMatch)
            {
                textValidate.text = "Match";
                textValidate.color = Color.green;
            }
            else
            {
                textValidate.text = "Mismatch";
                textValidate.color = Color.red;
            }
        }
        #endregion

        void UpdateBools()
        {
            ticker = ioServer.ticker;
            isEncrypting = encrypt.isEncrypting;
            isEncrypted = encrypt.isEncrypted;
            bCasting = ioServer.bCasting;
            hasData = ioServer.hasData;
            endOfStream = ioServer.endOfStream;
            currentColor = ioServer.colorOut;
            isDecrypting = decrypt.isDecrypting;
            isDecrypted = decrypt.isDecrypted;
        }

        #region Update
        void Update()
        {
            UpdateBools();

            if (_seedTextDirty && textShiftSeed != null && encrypt != null)
            {
                _seedTextDirty = false;
                textShiftSeed.text = encrypt.iSeedTxt;
            }

            if (bCasting && !endOfStream)
            {
                btn_encrypt.interactable = false;
                btn_send.interactable = false;
                btn_decrypt.interactable = false;
                btn_strCompare.interactable = false;
            }

            if (endOfStream && !isDecrypted)
            {
                btn_send.interactable = false;
                btn_decrypt.interactable = true;
            }

            if (isDecrypted)
            {
                btn_decrypt.interactable = false;
                btn_strCompare.interactable = true;

                UpdateDecryptSlider(100f);
                if (decryptProgressBar != null)
                    StopCoroutine(decryptProgressBar);
                textOutput.text = decrypt.outputText;
            }

            if (isEncrypted)
            {
                btn_encrypt.interactable = false;

                UpdateEncryptSlider(100f);
                if (encryptProgressBar != null)
                    StopCoroutine(encryptProgressBar);
            }

            if (isRendering && sentData && !endOfStream)
            {
                ioServer.Update();
            }

            if (!isRendering && sentData && !endOfStream && hasData)
            {
                btn_send.interactable = false;
                btn_decrypt.interactable = true;
                ioServer.endOfStream = true;
            }

            if (isEncrypted && !hasData)
            {
                btn_encrypt.interactable = false;
                btn_send.interactable = true;

                if (!runOnce)
                {
                    runOnce = true;
                    UpdateFileDataUI();
                }
            }
        }
        #endregion

        #region ProgressBar
        IEnumerator EncryptProgressBar()
        {
            if (isEncrypted)
            {
                UpdateEncryptSlider(100f);
                yield break;
            }

            float slideValue = 0.0f;

            while (!isEncrypted)
            {
                float endValue = encrypt != null ? encrypt.dataLengthTotal : 0f;
                encryptValue = encrypt != null ? (encrypt.dataPos1 + encrypt.dataPos2) : 0f;

                if (endValue > 0f && encryptValue > 0f)
                {
                    slideValue = Mathf.Clamp((encryptValue / endValue) * 100f, 0f, 99f);
                }
                else
                {
                    // Subtle ramp up to 10% while PBKDF2 key derivation initializes on background thread
                    slideValue = Mathf.MoveTowards(slideValue, 10f, Time.deltaTime * 15f);
                }

                UpdateEncryptSlider(slideValue);
                yield return null;
            }

            UpdateEncryptSlider(100f);
        }

        void UpdateEncryptSlider(float slideValue)
        {
            slider_EncryptPercentage.value = slideValue;
            encryptPercentage_txt.text = $"{Mathf.Round(slider_EncryptPercentage.value)}%";
            if (Mathf.Round(slider_EncryptPercentage.value) >= 100f)
            {
                sliderEncryptFillImage.color = Color.green;
            }
        }

        IEnumerator DecryptProgressBar()
        {
            if (isDecrypted)
            {
                UpdateDecryptSlider(100f);
                yield break;
            }

            float slideValue = 0.0f;

            while (!isDecrypted)
            {
                float endValue = decrypt != null ? decrypt.dataLengthTotal : 0f;
                decryptValue = decrypt != null ? (decrypt.dataPos1 + decrypt.dataPos2) : 0f;

                if (endValue > 0f && decryptValue > 0f)
                {
                    slideValue = Mathf.Clamp((decryptValue / endValue) * 100f, 0f, 99f);
                }
                else
                {
                    // Subtle ramp up to 10% while PBKDF2 key derivation initializes on background thread
                    slideValue = Mathf.MoveTowards(slideValue, 10f, Time.deltaTime * 15f);
                }

                UpdateDecryptSlider(slideValue);
                yield return null;
            }

            UpdateDecryptSlider(100f);
        }

        void UpdateDecryptSlider(float slideValue)
        {
            slider_DecryptPercentage.value = slideValue;
            decryptPercentage_txt.text = $"{Mathf.Round(slider_DecryptPercentage.value)}%";
            if (Mathf.Round(slider_DecryptPercentage.value) >= 100f)
            {
                sliderDecryptFillImage.color = Color.green;
            }
        }
        #endregion
    }
}