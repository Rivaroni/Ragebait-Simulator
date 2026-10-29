using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneLoaderManager : MonoBehaviour
{
    // Routed through the wipe when one exists, same as TreatButton — every
    // scene exit gets the same transition instead of only the ones that
    // happen to call SceneTransition directly.
    public void LoadScene(string sceneName)
    {
        if (SceneTransition.Instance != null)
            SceneTransition.Instance.LoadScene(sceneName);
        else
            SceneManager.LoadScene(sceneName);
    }
}
