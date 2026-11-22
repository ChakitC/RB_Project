using UnityEngine;

/// <summary>Basement can be the first scene or be entered with GameSetup's persistent services.</summary>
[DefaultExecutionOrder(-10000)]
[DisallowMultipleComponent]
public sealed class BasementGameplayBootstrap : MonoBehaviour
{
    [SerializeField] private SceneLoaderSystem gameplaySystemPrefab;

    private void Awake()
    {
        if (SceneLoaderSystem.Instance == null && FindFirstObjectByType<SceneLoaderSystem>() == null)
            Instantiate(gameplaySystemPrefab);
    }
}
