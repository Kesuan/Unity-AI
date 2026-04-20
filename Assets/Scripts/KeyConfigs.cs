using Unity.VisualScripting;
using UnityEngine;

[CreateAssetMenu(fileName = "KeyConfigs", menuName = "ScriptableObjects/KeyConfigs", order = 1)]
public class KeyConfigs : ScriptableObject
{
    [Header("MIMO")]
    [InspectorLabel("MIMO TTS Key")]
    public string MimoTTSKey;
}

public static class KeyConfigManager
{
    private static KeyConfigs _keyConfigs;

    public static KeyConfigs GetKeyConfigs()
    {
        if (_keyConfigs == null)
        {
            _keyConfigs = Resources.Load<KeyConfigs>("KeyConfigs");
        }
        return _keyConfigs;
    }
}
