// SpeechController.cs — Persistent Microphone Pattern
//
// KEY INSIGHT: Microphone.Start() and Microphone.End() are Android audio driver
// calls that block the main thread for 200–500 ms on Meta Quest. Calling them
// at button-press time causes a visible freeze on every voice interaction.
//
// Solution: start the microphone ONCE at app launch, leave it running in a
// looping AudioClip for the session lifetime. StartRecording / StopRecording
// are pure position reads — zero driver involvement, zero stall.

public class SpeechController : MonoBehaviour
{
    [Inject] private ISpeechRecognitionService _speechRecognitionService;
    [Inject] private SpeechServiceConfig _config;

    public event Action<string> onTranscriptionReady;
    public event Action<SpeechState> onStateChanged;

    private AudioClip _recordingClip;
    private string    _selectedMicName;
    private bool      _isMicReady;
    private bool      _isRecording;
    private int       _recordStartPosition;

    // Reused buffers — avoid per-recording GC allocations
    private float[] _tempSamples;
    private short[] _tempPcmData;

    // ── Startup ──────────────────────────────────────────────────────────────

    private void Start() => StartCoroutine(InitializeMicrophoneCoroutine());

    /// <summary>
    /// Pays the entire driver initialization cost during loading.
    /// After this coroutine completes, button presses are instant.
    /// </summary>
    private IEnumerator InitializeMicrophoneCoroutine()
    {
        yield return null; // let the scene finish loading
        yield return null;

        _selectedMicName = FindHeadsetMicrophone(); // "Oculus" keyword → fallback

        _recordingClip = Microphone.Start(
            _selectedMicName, /*loop*/ true,
            _config.maxRecordingDuration, _config.sampleRate);

        // Wait until the driver actually produces samples …
        int waited = 0;
        while (Microphone.GetPosition(_selectedMicName) <= 0 && waited < 120)
        {
            waited++;
            yield return null;
        }

        _isMicReady = true;
        // … then leave the microphone RUNNING permanently.
        // Microphone.End() is only called in OnDestroy().
    }

    // ── Recording ────────────────────────────────────────────────────────────

    /// <summary>No driver calls — just snapshot the circular buffer position.</summary>
    public void StartRecording()
    {
        if (!_isMicReady || _isRecording) return;

        _recordStartPosition = Microphone.GetPosition(_selectedMicName);
        _isRecording = true;
        SetState(SpeechState.Recording);
    }

    /// <summary>Read position + slice buffer. Still no driver calls.</summary>
    public async void StopRecording()
    {
        if (!_isRecording) return;

        int endPosition = Microphone.GetPosition(_selectedMicName);
        _isRecording    = false;
        SetState(SpeechState.Processing);

        byte[] pcm           = GetRecordedAudio(_recordStartPosition, endPosition);
        string transcription = await _speechRecognitionService.SendAudioAsync(pcm);

        if (!string.IsNullOrEmpty(transcription))
            onTranscriptionReady?.Invoke(transcription);

        SetState(SpeechState.Idle);
    }

    // ── Audio extraction ─────────────────────────────────────────────────────

    /// <summary>Slices the circular AudioClip buffer, handles wrap-around.</summary>
    private byte[] GetRecordedAudio(int start, int end)
    {
        int total       = _recordingClip.samples;
        int sampleCount = end > start ? end - start : total - start + end;
        if (sampleCount <= 0) return Array.Empty<byte>();

        if (_tempSamples == null || _tempSamples.Length < total)
            _tempSamples = new float[total];

        _recordingClip.GetData(_tempSamples, 0);

        if (_tempPcmData == null || _tempPcmData.Length < sampleCount)
            _tempPcmData = new short[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float s = Mathf.Clamp(_tempSamples[(start + i) % total], -1f, 1f);
            _tempPcmData[i] = (short)(s * short.MaxValue);
        }

        byte[] bytes = new byte[sampleCount * 2];
        Buffer.BlockCopy(_tempPcmData, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    // ── Cleanup ───────────────────────────────────────────────────────────────

    private void OnDestroy()
    {
        // Only place in the entire class where the driver is touched again.
        if (!string.IsNullOrEmpty(_selectedMicName) && Microphone.IsRecording(_selectedMicName))
            Microphone.End(_selectedMicName);

        if (_recordingClip != null) Destroy(_recordingClip);
    }
}
