using System;
using UnityEngine;

namespace Evernorth.StaticVeil.Core
{
    public sealed class IOServer : MonoBehaviour
    {
        [Range(1, 60)]
        public int FramesPerSecond = 15;

        public bool IsPlaying { get; private set; }
        public int CurrentIndex { get; private set; }
        public int TotalFrames => _bytes?.Length ?? 0;

        public Color32 CurrentColor { get; private set; } = new Color32(0, 0, 0, 255);
        public string CurrentHex { get; private set; } = "#000000";

        public event Action<int, int, Color32, string> OnFrameChanged;

        private byte[] _bytes = Array.Empty<byte>();
        private float _accumulator;

        public void LoadStream(byte[] data)
        {
            _bytes = data ?? Array.Empty<byte>();
            ResetStream();
        }

        public void Play()
        {
            if (TotalFrames == 0) return;
            IsPlaying = true;
        }

        public void Pause()
        {
            IsPlaying = false;
        }

        public void TogglePlay()
        {
            if (IsPlaying) Pause();
            else Play();
        }

        public void ResetStream()
        {
            IsPlaying = false;
            CurrentIndex = 0;
            _accumulator = 0f;
            SampleCurrent();
        }

        public void SetFps(int fps)
        {
            FramesPerSecond = Mathf.Clamp(fps, 1, 60);
        }

        private void Update()
        {
            if (!IsPlaying || TotalFrames == 0) return;

            float stepInterval = 1f / Mathf.Max(1, FramesPerSecond);
            _accumulator += Time.unscaledDeltaTime;

            while (_accumulator >= stepInterval)
            {
                _accumulator -= stepInterval;
                CurrentIndex++;
                if (CurrentIndex >= TotalFrames)
                {
                    CurrentIndex = TotalFrames - 1;
                    IsPlaying = false;
                    SampleCurrent();
                    break;
                }
                SampleCurrent();
            }
        }

        private void SampleCurrent()
        {
            if (TotalFrames == 0)
            {
                CurrentColor = new Color32(0, 0, 0, 255);
                CurrentHex = "#000000";
                OnFrameChanged?.Invoke(0, 0, CurrentColor, CurrentHex);
                return;
            }

            byte b0 = _bytes[CurrentIndex];
            byte b1 = (CurrentIndex + 1) < TotalFrames ? _bytes[CurrentIndex + 1] : (byte)0;
            byte b2 = (CurrentIndex + 2) < TotalFrames ? _bytes[CurrentIndex + 2] : (byte)0;

            CurrentColor = new Color32(b0, b1, b2, 255);
            CurrentHex = $"#{b0:X2}{b1:X2}{b2:X2}";
            OnFrameChanged?.Invoke(CurrentIndex + 1, TotalFrames, CurrentColor, CurrentHex);
        }
    }
}