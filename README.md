# VR Car Showroom

![Unity](https://img.shields.io/badge/Unity-2022.3_LTS-black?logo=unity&logoColor=white)
![Platform](https://img.shields.io/badge/Platform-Meta_Quest-5C5CFF?logo=oculus&logoColor=white)
![Language](https://img.shields.io/badge/C%23-10.0-512BD4?logo=dotnet&logoColor=white)
![Rendering](https://img.shields.io/badge/Pipeline-URP-brightgreen)
![XR](https://img.shields.io/badge/OpenXR-1.15-blue)

An immersive VR car dealership experience for Meta Quest. Visitors explore vehicles in a
virtual showroom, customize paint in real time, and consult an AI sales assistant through
natural voice conversation.

---

> **Screenshots**
> ![Showroom](media/showroom-vr_screenshot-8.jpg)
> ![Showroom](media/showroom-vr_screenshot-1.jpg)
> ![Showroom](media/showroom-vr_screenshot-2.jpg)
> ![Showroom](media/showroom-vr_screenshot-3.jpg)
> ![Showroom](media/showroom-vr_screenshot-5.jpg)
> ![Showroom](media/showroom-vr_screenshot-7.jpg)
> ![Showroom](media/showroom-vr_screenshot-10.jpg)

---

## Demo

> **Video walkthrough**
> [![Watch the demo](media/showroom-vr_screenshot-8.jpg)](https://youtube.com/shorts/rnjNHfZVuOM?feature=share)

---

## Features

| # | Feature | Description |
|---|---------|-------------|
| 1 | **AI Sales Assistant** | Context-aware chat powered by a remote LLM. Knows the active car's specs and the dealership profile. |
| 2 | **Voice Input** | Hold-to-talk microphone with server-side speech-to-text. Zero-lag start thanks to a persistent microphone strategy. |
| 3 | **Dynamic Car Loading** | Vehicles are Addressable assets — swapped at runtime with no scene reload and no memory leaks. |
| 4 | **Paint Customization** | Per-car color presets applied via DOTween transitions and Material Property Blocks (no material duplication). |
| 5 | **Comfort HUD** | World-locked UI panel with a 40° dead-zone — follows the player's body, not every head twitch. |
| 6 | **Clean Architecture** | Full MVC + Zenject DI. Every service is hidden behind an interface; configs are ScriptableObjects. |

---

## Architecture

```
┌─────────────────────────────────────────────────────────┐
│                         Views                           │
│   AIChatView · CarSelectView · CarPaintView · HudPivot  │
│              MonoBehaviours · Unity UI events           │
└───────────────────────┬─────────────────────────────────┘
                        │ C# events / method calls
┌───────────────────────▼─────────────────────────────────┐
│                      Controllers                        │
│         AIChatController · CarController                │
│              Plain C# · IInitializable (Zenject)        │
└───────────────────────┬─────────────────────────────────┘
                        │ interface calls
┌───────────────────────▼─────────────────────────────────┐
│                       Services                          │
│     AIService · SpeechRecognitionService · CarPaint     │
│              Plain C# · injected by interface           │
└───────────────────────┬─────────────────────────────────┘
                        │ HTTP POST
                  ┌─────▼──────┐
                  │  REST API  │
                  │ /chat      │
                  │ /speech    │
                  └────────────┘
```

**Dependency injection** is handled entirely by **Zenject**. A single `ProjectInstaller`
ScriptableObject registers all services, controllers, and configs — no service locators,
no `FindObjectOfType`, no singletons with static state.

---

## Tech Stack

| Layer | Technology |
|-------|-----------|
| Engine | Unity 2022.3 LTS |
| Rendering | Universal Render Pipeline (URP) |
| VR SDK | Meta XR SDK 85.0 + OpenXR 1.15 |
| XR Input | Unity XR Interaction Toolkit 2.6.5 |
| Hand Tracking | Unity XR Hands 1.7.3 |
| DI Container | Zenject |
| Animation | DOTween |
| Asset Loading | Addressables 1.22.3 |
| UI Text | TextMeshPro 3.0.7 |
| Language | C# 10 / .NET Standard 2.1 |

---

## Code Highlights

Four self-contained excerpts that illustrate the most interesting engineering decisions.
Full sources are in [`snippets/`](snippets/).

---

### 1. Persistent Microphone — Eliminating VR Input Lag

**The problem:** on Meta Quest, `Microphone.Start()` and `Microphone.End()` are Android
audio driver calls that block the main thread for 200–500 ms. Calling them at button-press
time produces a visible freeze every single interaction.

**The solution:** start the microphone once at app launch and leave it running permanently
in a looping `AudioClip`. `StartRecording` and `StopRecording` become pure position reads
with zero driver involvement.

```csharp
// SpeechController.cs (excerpt)

/// Runs once at startup. Pays the driver cost here so button presses are instant.
private IEnumerator InitializeMicrophoneCoroutine()
{
    yield return null; // let the scene finish loading
    yield return null;

    _selectedMicName = FindHeadsetMicrophone(); // "Oculus" keyword → fallback
    _recordingClip   = Microphone.Start(_selectedMicName, /*loop*/ true,
                                        _config.maxRecordingDuration, _config.sampleRate);

    // Wait until the driver produces samples, then leave the mic RUNNING.
    while (Microphone.GetPosition(_selectedMicName) <= 0) yield return null;

    _isMicReady = true;
    // No Microphone.End() — the mic stays alive for the session lifetime.
}

// Zero driver calls. Just snapshot the circular buffer position.
public void StartRecording()
{
    _recordStartPosition = Microphone.GetPosition(_selectedMicName);
    _isRecording = true;
}

public async void StopRecording()
{
    int endPosition = Microphone.GetPosition(_selectedMicName);
    _isRecording    = false;

    byte[] pcm           = GetRecordedAudio(_recordStartPosition, endPosition);
    string transcription = await _speechRecognitionService.SendAudioAsync(pcm);

    onTranscriptionReady?.Invoke(transcription);
}

// Handles circular-buffer wrap-around transparently.
private byte[] GetRecordedAudio(int start, int end)
{
    int total      = _recordingClip.samples;
    int sampleCount = end > start ? end - start : total - start + end;

    _recordingClip.GetData(_tempSamples, 0); // reused float[] — no GC

    for (int i = 0; i < sampleCount; i++)
    {
        float s = Mathf.Clamp(_tempSamples[(start + i) % total], -1f, 1f);
        _tempPcmData[i] = (short)(s * short.MaxValue);
    }

    byte[] bytes = new byte[sampleCount * 2];
    Buffer.BlockCopy(_tempPcmData, 0, bytes, 0, bytes.Length);
    return bytes;
}
```

> **Result:** button response became instantaneous. The entire driver initialization cost
> (previously paid on every hold-to-talk press) now occurs once during the loading screen.

---

### 2. Context-Aware AI with Client-Side History

The backend is deliberately stateless. The client owns the conversation history, trims it
to a rolling window of 10 messages, and rebuilds the full context payload on every request.
Switching cars clears history automatically so the assistant never confuses specs.

```csharp
// AIService.cs (excerpt)

private readonly List<ChatMessage> _chatHistory = new();
private const int MaxHistoryLength = 10;

// Called by CarController when the user picks a different vehicle.
public void SetCarContext(string context, bool clearHistory = true)
{
    _currentCarContext = context;
    if (clearHistory) _chatHistory.Clear();
}

public async Task<string> SendMessageAsync(string userMessage)
{
    _chatHistory.Add(new ChatMessage("user", userMessage));

    // Every request ships: system prompt + dealership context + car spec + full history.
    var payload = new AIRequest(
        systemPrompt:   _aiConfig.systemPrompt.text,
        messages:       _chatHistory.ToArray(),
        partnerContext: _currentPartnerContext,
        carContext:     _currentCarContext,
        sessionId:      _sessionId                 // device unique ID
    );

    string responseJson = await SendHttpPostAsync(_aiConfig.serverUrl, payload);
    string reply        = JsonUtility.FromJson<AIResponse>(responseJson).message;

    _chatHistory.Add(new ChatMessage("assistant", reply));

    // Trim oldest messages to stay within the token budget.
    while (_chatHistory.Count > MaxHistoryLength)
        _chatHistory.RemoveAt(0);

    return reply;
}
```

---

### 3. Dependency Injection — Single Source of Truth

Every binding lives in one `ScriptableObjectInstaller`. Swapping an implementation (e.g.,
switching the speech backend) is a one-line change with zero scene edits.

```csharp
// ProjectInstaller.cs (excerpt)

public override void InstallBindings()
{
    // ScriptableObject configs — assigned in the Inspector, injected everywhere.
    Container.BindInstance(_aiServiceConfig).AsSingle();
    Container.BindInstance(_speechServiceConfig).AsSingle();
    Container.BindInstance(_partnerConfig).AsSingle();

    // Services registered by interface → easy to swap or mock in tests.
    Container.Bind<IAIService>().To<AIService>().AsSingle();
    Container.Bind<ISpeechRecognitionService>().To<SpeechRecognitionService>().AsSingle();
    Container.Bind<ICarPaintService>().To<CarPaintService>().AsSingle();

    // Controllers participate in Zenject's IInitializable lifecycle.
    Container.BindInterfacesAndSelfTo<AIChatController>().AsSingle();
    Container.BindInterfacesAndSelfTo<CarController>().AsSingle();
}
```

---

### 4. VR-Comfort HUD — Dead-Zone Rotation

A naive "always face the player" UI spins every time the head moves, causing disorientation.
This pivot only catches up when the head drifts **more than 40°** from the HUD's current
direction, then smoothly interpolates — yaw only, never pitch or roll.

```csharp
// HudPivot.cs (excerpt)

private void LazyFollowHeadYaw()
{
    float headYaw   = _headTransform.eulerAngles.y;
    float angleDiff = Mathf.DeltaAngle(_currentYaw, headYaw);

    // The HUD doesn't move while the player glances around freely.
    // It only slides once the head has drifted past the dead-zone boundary.
    if (Mathf.Abs(angleDiff) > _angularThreshold)
        _targetYaw = headYaw - Mathf.Sign(angleDiff) * _angularThreshold;

    // Smooth catch-up — no sudden snapping.
    _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw,
                                  Time.deltaTime * _rotationFollowSpeed);

    // Pure yaw rotation keeps the HUD perfectly vertical at all times.
    transform.rotation = Quaternion.Euler(0f, _currentYaw, 0f);
}
```

---

## Potential Applications

Beyond a car dealership, the same architecture applies to any product that benefits from
an immersive 3D preview and a conversational product advisor:

- **Real estate** — walk through apartments, ask the AI about amenities and pricing
- **Furniture & interior design** — swap materials and configurations in real time
- **Industrial equipment** — inspect machinery in 3D before purchase, guided by an AI
- **Luxury retail** — watches, yachts, aircraft: anything too large or rare for a physical showroom
- **Training simulators** — replace the sales assistant with a subject-matter expert for onboarding

The backend server is fully decoupled; the AI persona, knowledge base, and 3D assets can
all be swapped without touching the Unity codebase.

---

## Project Structure

```
Assets/_Project/Scripts/
├── Configs/          ScriptableObject configs (AI, Speech, Cars, UI)
├── Controllers/      Business logic: Chat, Car selection, Speech recording
├── Services/         HTTP clients: AI chat, Speech-to-text, Paint routing
├── Views/            MonoBehaviour UI layer (Chat, CarSelect, Paint, HUD)
├── Models/           Plain C# data types and enums
├── Core/
│   ├── Interfaces/   IAIService, ISpeechRecognitionService, ICarPaintService …
│   └── Installers/   ProjectInstaller (Zenject)
└── Utils/            WavUtils, ContentSizeFitterEx
```

34 custom C# scripts · 2 scenes · 0 static singletons

---

## Author

**Egor** — Unity / VR developer

> _tg: @skrininshot_
