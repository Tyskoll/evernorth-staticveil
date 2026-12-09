using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Evernorth.StaticVeil.UI
{
    [Serializable]
    public sealed class UIRefs
    {
        public Canvas RootCanvas;

        // Top Header & Modal
        public TMP_Text LatencyText;
        public Button OpenSpecsBtn;
        public GameObject SpecsModalPanel;
        public Button CloseSpecsBtn;

        // Key & Mode Bar
        public TMP_InputField PassphraseInput;
        public TMP_Text EntropyModeBadge;
        public Button TogglePassphraseBtn;
        public Button GenPassphraseBtn;
        public Button CarrierPngBtn;
        public Button CarrierGlyphBtn;
        public Button CarrierOpticalBtn;
        public Button EncryptBtn;
        public Button DecryptBtn;

        // Progress & Status Strip
        public TMP_Text StatusText;
        public Image ProgressFillImage;
        public TMP_Text ProgressText;

        // Column 1: Source Payload
        public TMP_Dropdown PresetDropdown;
        public Button LoadFileBtn;
        public TMP_InputField InputPayloadField;
        public TMP_Text InputStatsText;
        public Button CopyInputBtn;
        public Button ClearInputBtn;

        // Column 2: Encrypted Carrier Stage
        public Button UploadPngBtn;
        public Button SavePngBtn;
        public GameObject PixelStagePanel;
        public RawImage CarrierRawImage;
        public GameObject PixelInspectorBar;
        public TMP_Text PixelInspectorText;
        public TMP_Text GridStatText;
        public TMP_Text UniqueVoxelsStatText;
        public TMP_Text EntropyStatText;

        public GameObject GlyphStagePanel;
        public TMP_InputField GlyphTextField;
        public TMP_Text GlyphLenText;
        public Button CopyGlyphBtn;

        public GameObject StreamStagePanel;
        public RawImage StreamRawImage;
        public TMP_Text StreamHexLabel;
        public TMP_Text StreamTelemetryText;
        public Button PlayStreamBtn;
        public Button ResetStreamBtn;
        public Slider StreamFpsSlider;
        public TMP_Text StreamFpsText;

        // Column 3: Decrypted Output & Integrity
        public TMP_Text IntegrityBadgeText;
        public TMP_InputField DecryptedOutputField;
        public TMP_Text OutputStatsText;
        public Button CompareBtn;
        public Button CopyOutputBtn;

        // Bottom Keystream Bar & Footer
        public TMP_Text IvReadoutText;
        public TMP_InputField ISeedHexField;
        public TMP_Text FooterCopyrightText;
        public Image FooterLogoImage;

        public static void EnsureEventSystem()
        {
            var existing = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
            if (existing != null)
            {
                EnsureInputModule(existing.gameObject);
                return;
            }

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            EnsureInputModule(esGo);
        }

        private static void EnsureInputModule(GameObject esGo)
        {
            Type inputSysType = FindInputSystemUIModuleType();
            if (inputSysType != null)
            {
                var oldStandalone = esGo.GetComponent<StandaloneInputModule>();
                if (oldStandalone != null) oldStandalone.enabled = false;
                if (esGo.GetComponent(inputSysType) == null)
                {
                    esGo.AddComponent(inputSysType);
                }
            }
            else if (esGo.GetComponent<StandaloneInputModule>() == null)
            {
                esGo.AddComponent<StandaloneInputModule>();
            }
        }

        private static Type FindInputSystemUIModuleType()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule");
                if (t != null) return t;
            }
            return null;
        }
    }
}