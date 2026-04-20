using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

[RequireComponent(typeof(AudioSource))]
public class MimoTTS : MonoBehaviour
{
	private const string Endpoint = "https://api.xiaomimimo.com/v1/chat/completions";
	private const string ModelName = "mimo-v2-tts";
	private const string AudioFormat = "pcm16";
	private const int SampleRate = 24000;

	[Header("Credentials")]
	[SerializeField] private KeyConfigs keyConfigs;

	[Header("Request")]
	[SerializeField] private string sampleText = "You are UN-BE-LIEVABLE! I am sooooo done with your constant lies. GET. OUT!";
	[SerializeField] private string voice = "default_en";
	[SerializeField] private bool speakOnStart;

	[Header("Playback")]
	[SerializeField] private AudioSource audioSource;

	private readonly List<float> pcmSamples = new List<float>(SampleRate * 10);
	private Coroutine currentRequest;

	private void Awake()
	{
		if (audioSource == null)
		{
			audioSource = GetComponent<AudioSource>();
		}
	}

	private void Start()
	{
		if (speakOnStart)
		{
			SpeakSample();
		}
	}

	[ContextMenu("Speak Sample")]
	public void SpeakSample()
	{
		Speak(sampleText);
	}

	public void Speak(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			Debug.LogWarning("MimoTTS: 文本为空，已取消请求。");
			return;
		}

		if (currentRequest != null)
		{
			StopCoroutine(currentRequest);
		}

		currentRequest = StartCoroutine(SendStreamingRequest(text));
	}

	private IEnumerator SendStreamingRequest(string text)
	{
		string apiKey = ResolveApiKey();
		if (string.IsNullOrWhiteSpace(apiKey))
		{
			Debug.LogError("MimoTTS: 未找到 API Key。请在 Inspector 中绑定 KeyConfigs，或确保 KeyConfigs 可被 KeyConfigManager 正常加载。");
			currentRequest = null;
			yield break;
		}

		pcmSamples.Clear();

		var requestBody = new MimoRequest
		{
			model = ModelName,
			messages = new[]
			{
				new MimoMessage
				{
					role = "assistant",
					content = text
				}
			},
			audio = new MimoAudio
			{
				format = AudioFormat,
				voice = voice
			},
			stream = true
		};

		using (var request = new UnityWebRequest(Endpoint, UnityWebRequest.kHttpVerbPOST))
		{
			byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(requestBody));
			request.uploadHandler = new UploadHandlerRaw(body);
			request.downloadHandler = new MimoStreamDownloadHandler(HandleStreamEvent);
			request.disposeUploadHandlerOnDispose = true;
			request.disposeDownloadHandlerOnDispose = true;
			request.SetRequestHeader("Content-Type", "application/json");
			request.SetRequestHeader("api-key", apiKey);
			request.timeout = 0;

			yield return request.SendWebRequest();

			if (request.result != UnityWebRequest.Result.Success)
			{
				Debug.LogError($"MimoTTS: 请求失败: {request.error}\n{request.downloadHandler.text}");
				currentRequest = null;
				yield break;
			}
		}

		if (pcmSamples.Count == 0)
		{
			Debug.LogWarning("MimoTTS: 请求完成，但没有收到任何音频数据。");
			currentRequest = null;
			yield break;
		}

		PlayCollectedAudio();
		currentRequest = null;
	}

	private void HandleStreamEvent(string payload)
	{
		if (string.IsNullOrWhiteSpace(payload) || payload == "[DONE]")
		{
			return;
		}

		try
		{
			StreamChunk chunk = JsonUtility.FromJson<StreamChunk>(payload);
			if (chunk?.choices == null)
			{
				return;
			}

			for (int i = 0; i < chunk.choices.Length; i++)
			{
				string base64Audio = chunk.choices[i]?.delta?.audio?.data;
				if (string.IsNullOrEmpty(base64Audio))
				{
					continue;
				}

				byte[] pcmBytes = Convert.FromBase64String(base64Audio);
				AppendPcm16Samples(pcmBytes);
			}
		}
		catch (Exception exception)
		{
			Debug.LogWarning($"MimoTTS: 解析流式响应失败。\n{exception.Message}\nPayload: {payload}");
		}
	}

	private void AppendPcm16Samples(byte[] pcmBytes)
	{
		for (int i = 0; i + 1 < pcmBytes.Length; i += 2)
		{
			short sample = (short)(pcmBytes[i] | (pcmBytes[i + 1] << 8));
			pcmSamples.Add(sample / 32768f);
		}
	}

	private void PlayCollectedAudio()
	{
		AudioClip clip = AudioClip.Create(
			$"MimoTTS_{DateTime.Now:HHmmss}",
			pcmSamples.Count,
			1,
			SampleRate,
			false);

		clip.SetData(pcmSamples.ToArray(), 0);
		audioSource.Stop();
		audioSource.clip = clip;
		audioSource.Play();
	}

	private string ResolveApiKey()
	{
		if (keyConfigs != null && !string.IsNullOrWhiteSpace(keyConfigs.MimoTTSKey))
		{
			return keyConfigs.MimoTTSKey;
		}

		KeyConfigs loadedConfigs = KeyConfigManager.GetKeyConfigs();
		if (loadedConfigs != null && !string.IsNullOrWhiteSpace(loadedConfigs.MimoTTSKey))
		{
			return loadedConfigs.MimoTTSKey;
		}

		return null;
	}

	[Serializable]
	private class MimoRequest
	{
		public string model;
		public MimoMessage[] messages;
		public MimoAudio audio;
		public bool stream;
	}

	[Serializable]
	private class MimoMessage
	{
		public string role;
		public string content;
	}

	[Serializable]
	private class MimoAudio
	{
		public string format;
		public string voice;
	}

	[Serializable]
	private class StreamChunk
	{
		public StreamChoice[] choices;
	}

	[Serializable]
	private class StreamChoice
	{
		public StreamDelta delta;
	}

	[Serializable]
	private class StreamDelta
	{
		public StreamAudio audio;
	}

	[Serializable]
	private class StreamAudio
	{
		public string data;
	}

	private sealed class MimoStreamDownloadHandler : DownloadHandlerScript
	{
		private readonly Action<string> onEventReceived;
		private readonly Decoder utf8Decoder = Encoding.UTF8.GetDecoder();
		private readonly StringBuilder currentLine = new StringBuilder();
		private readonly StringBuilder currentEvent = new StringBuilder();
		private readonly char[] charBuffer = new char[8192];

		public MimoStreamDownloadHandler(Action<string> onEventReceived) : base(new byte[8192])
		{
			this.onEventReceived = onEventReceived;
		}

		protected override bool ReceiveData(byte[] data, int dataLength)
		{
			if (data == null || dataLength <= 0)
			{
				return true;
			}

			int charCount = utf8Decoder.GetChars(data, 0, dataLength, charBuffer, 0, false);
			for (int i = 0; i < charCount; i++)
			{
				char character = charBuffer[i];
				if (character == '\r')
				{
					continue;
				}

				if (character == '\n')
				{
					FlushLine();
					continue;
				}

				currentLine.Append(character);
			}

			return true;
		}

		protected override void CompleteContent()
		{
			if (currentLine.Length > 0)
			{
				FlushLine();
			}

			FlushEvent();
			base.CompleteContent();
		}

		private void FlushLine()
		{
			string line = currentLine.ToString();
			currentLine.Clear();

			if (line.Length == 0)
			{
				FlushEvent();
				return;
			}

			if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}

			string payload = line.Substring(5).TrimStart();
			if (currentEvent.Length > 0)
			{
				currentEvent.Append('\n');
			}

			currentEvent.Append(payload);
		}

		private void FlushEvent()
		{
			if (currentEvent.Length == 0)
			{
				return;
			}

			onEventReceived?.Invoke(currentEvent.ToString());
			currentEvent.Clear();
		}
	}
}
