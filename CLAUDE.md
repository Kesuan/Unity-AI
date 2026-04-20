# CLAUDE.md

This file provides guidance to Kscc (claudexxxxxx.ai/code) when working with code in this repository.

## Project Overview

Unity C# project ("AI Project") that integrates Xiaomi MIMO Text-to-Speech API. The project uses streaming SSE responses to receive base64-encoded PCM16 audio chunks, decodes them in real-time, and plays them via Unity's AudioSource.

## Architecture

- **`Assets/Scripts/MimoTTS.cs`** — Core TTS component. A `MonoBehaviour` that sends streaming requests to `https://api.xiaomimimo.com/v1/chat/completions`, parses SSE `data:` lines via a custom `DownloadHandlerScript` subclass (`MimoStreamDownloadHandler`), decodes base64 PCM16 audio chunks into `float` samples, and plays the assembled `AudioClip` through an attached `AudioSource`.
- **`Assets/Scripts/KeyConfigs.cs`** — A `ScriptableObject` (`KeyConfigs`) holding API credentials (`MimoTTSKey`), plus a static `KeyConfigManager` that loads it from `Resources.Load` at runtime.
- **`Assets/ScriptObjects/KeyConfigs.asset`** — The ScriptableObject instance storing the actual API key (must live in a `Resources` folder or be assigned directly in the Inspector).
- **`MimoTTS_API.md`** — Reference documentation for the MIMO TTS API (curl + Python examples).

## Key Data Flow

1. `MimoTTS.Speak(text)` starts a coroutine → builds a JSON request body with `mimo-v2-tts` model and `pcm16` format.
2. `MimoStreamDownloadHandler` parses `data:` lines from the SSE stream, accumulates multi-line payloads, and invokes a callback per event.
3. Each event's `choices[].delta.audio.data` (base64) is decoded to PCM16 bytes → normalized to `float[]` samples.
4. After the stream completes, an `AudioClip` is created from the collected samples and played.

## API Key Configuration

The API key is resolved in this order:
1. `MimoTTS.keyConfigs` field (serialized in Inspector)
2. Fallback: `KeyConfigManager.GetKeyConfigs()` → `Resources.Load<KeyConfigs>("KeyConfigs")`

To set the key, either assign a `KeyConfigs` asset in the Inspector or place one in a `Resources` folder named `KeyConfigs`.

## Dependencies

- Unity (uses `UnityEngine`, `UnityEngine.Networking`, `Unity.VisualScripting`)
- No external package manager dependencies beyond Unity built-ins

## Configuration Constants (in MimoTTS.cs)

- `Endpoint`: `https://api.xiaomimimo.com/v1/chat/completions`
- `ModelName`: `mimo-v2-tts`
- `AudioFormat`: `pcm16` (must be pcm16 for streaming/chunk concatenation)
- `SampleRate`: `24000` (24kHz mono PCM16LE)
