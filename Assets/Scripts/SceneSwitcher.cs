using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneSwitcher : MonoBehaviour
{
    public void switchScene(string name)
    {
        if (name != null) { SceneManager.LoadScene(name); }

        return;
    }
    public void switchSceneByIndex(int Index = -1)
    {
        if (Index >= 0) { SceneManager.LoadScene(Index); }

        return;
    }

    public void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
