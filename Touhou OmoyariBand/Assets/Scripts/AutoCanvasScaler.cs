using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasScaler))]
public class AutoCanvasScaler : MonoBehaviour
{
    [SerializeField] Vector2 referenceResolution = new Vector2(1920, 1080);

    CanvasScaler scaler;
    int lastW, lastH;

    void Awake()
    {
        scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = referenceResolution;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        Apply();
    }

    void Update()
    {
        // Reaplica se a janela mudar de tamanho
        if (Screen.width != lastW || Screen.height != lastH)
            Apply();
    }

    void Apply()
    {
        lastW = Screen.width;
        lastH = Screen.height;


        float screenAspect = (float)Screen.width / Screen.height;
        float refAspect = referenceResolution.x / referenceResolution.y;

        // Tela mais larga que 16:9 -> prioriza altura
        // Tela mais estreita que 16:9 -> prioriza largura
        scaler.matchWidthOrHeight = screenAspect >= refAspect ? 1f : 0f;
    }
}