using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Escurece o sprite no lado para onde ele está se movendo na horizontal (esquerda ou direita)
/// e volta ao normal quando ele para no eixo horizontal.
/// Funciona em qualquer objeto com SpriteRenderer que se mova (Player, Bosses...):
/// a velocidade é medida pela própria posição, então não depende de nenhum outro script.
///
/// Modo Gradient: um degradê escuro cobre só o corpo do sprite, no lado da frente (não precisa de shader).
/// Modo UniformTint: o sprite inteiro escurece (alternativa mais simples).
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class MoveDirectionShade : MonoBehaviour
{
    public enum ShadeMode { Gradient, UniformTint }

    [Header("Efeito")]
    [Tooltip("Gradient = degradê escuro no lado do movimento. UniformTint = o sprite inteiro escurece.")]
    [SerializeField] private ShadeMode mode = ShadeMode.Gradient;

    [Tooltip("Quão escuro fica no máximo (0 = nada, 1 = preto total).")]
    [SerializeField, Range(0f, 1f)] private float maxDarkness = 0.55f;

    [Tooltip("Liga para escurecer o lado de TRÁS (o oposto ao movimento) em vez do lado da frente.")]
    [SerializeField] private bool darkenTrailingSide = false;

    [Header("Degradê (só modo Gradient)")]
    [Tooltip("Onde o escurecimento começa, da borda de trás (0) até a borda da frente (1). 0.25 = começa a 25% da largura.")]
    [SerializeField, Range(0f, 0.9f)] private float gradientStart = 0.25f;

    [Tooltip("Curva do degradê. 1 = linear. Maior = o escuro fica concentrado na borda.")]
    [SerializeField, Range(0.5f, 3f)] private float gradientPower = 1f;

    [Tooltip("Ordem da camada do efeito em relação ao sprite (1 = logo acima dele).")]
    [SerializeField] private int sortingOrderOffset = 1;

    [Header("Movimento")]
    [Tooltip("Velocidade horizontal (unidades por segundo) em que o efeito chega ao máximo.")]
    [SerializeField] private float fullShadeSpeed = 4f;

    [Tooltip("Abaixo desta velocidade horizontal, o sprite é considerado parado no eixo horizontal.")]
    [SerializeField] private float deadZoneSpeed = 0.3f;

    [Tooltip("Rapidez com que o sprite escurece ao começar a se mover (maior = mais rápido).")]
    [SerializeField] private float darkenSpeed = 8f;

    [Tooltip("Rapidez com que o sprite volta ao normal ao parar (maior = mais rápido).")]
    [SerializeField] private float recoverSpeed = 5f;

    [Tooltip("Ignora deslocamentos maiores que isto em um único frame (teleportes, troca de posição).")]
    [SerializeField] private float ignoreJumpDistance = 3f;

    private SpriteRenderer main;
    private SpriteRenderer overlay;
    private Color baseColor;

    private Vector3 lastPosition;
    private float smoothedVx;
    private float shade; // -1 = indo para a esquerda ... 0 = parado ... 1 = indo para a direita

    // Para cada sprite original: [0] = escuro na esquerda da textura, [1] = escuro na direita da textura
    private readonly Dictionary<Sprite, Sprite[]> cache = new Dictionary<Sprite, Sprite[]>();
    private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();
    private bool gradientUnavailable;

    private void Awake()
    {
        main = GetComponent<SpriteRenderer>();
        baseColor = main.color;
    }

    private void Start()
    {
        lastPosition = transform.position;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return; // jogo pausado/congelado: mantém o estado atual

        // 1. Velocidade horizontal real, medida pela posição e levemente suavizada
        Vector3 position = transform.position;
        float dx = position.x - lastPosition.x;
        lastPosition = position;

        if (Mathf.Abs(dx) <= ignoreJumpDistance)
        {
            float instantVx = dx / dt;
            float smoothing = 1f - Mathf.Exp(-dt / 0.06f);
            smoothedVx = Mathf.Lerp(smoothedVx, instantVx, smoothing);
        }
        else
        {
            smoothedVx = 0f;
        }

        // 2. Alvo do efeito: parado = 0, em movimento = lado e intensidade conforme a velocidade
        float absV = Mathf.Abs(smoothedVx);
        float target = absV < deadZoneSpeed
            ? 0f
            : Mathf.Sign(smoothedVx) * Mathf.Clamp01(absV / Mathf.Max(0.01f, fullShadeSpeed));

        // Escurece rápido ao começar a andar e volta ao normal ao parar (ou ao trocar de lado)
        float speed = Mathf.Abs(target) > Mathf.Abs(shade) ? darkenSpeed : recoverSpeed;
        shade = Mathf.MoveTowards(shade, target, speed * dt);

        // 3. Aplica
        float intensity = Mathf.Abs(shade);

        if (mode == ShadeMode.Gradient && !gradientUnavailable)
        {
            ApplyGradient(intensity);
        }
        else
        {
            ApplyUniform(intensity);
        }
    }

    // ---------------- Modo Gradient ----------------

    private void ApplyGradient(float intensity)
    {
        Sprite current = main.sprite;

        if (intensity < 0.003f || current == null)
        {
            if (overlay != null) overlay.enabled = false;
            return;
        }

        Sprite[] variants = GetVariants(current);
        if (variants == null)
        {
            // Este sprite não pode virar degradê: usa o escurecimento simples
            gradientUnavailable = true;
            if (overlay != null) overlay.enabled = false;
            ApplyUniform(intensity);
            return;
        }

        EnsureOverlay();

        // Lado do mundo que deve escurecer
        bool darkOnWorldRight = (shade > 0f) ^ darkenTrailingSide;

        // Se o sprite está espelhado (flipX ou escala negativa), o lado da textura é o inverso
        bool mirrored = main.flipX ^ (transform.lossyScale.x < 0f);
        bool darkOnTextureRight = darkOnWorldRight ^ mirrored;

        overlay.sprite = variants[darkOnTextureRight ? 1 : 0];
        overlay.flipX = main.flipX;
        overlay.flipY = main.flipY;
        overlay.sortingLayerID = main.sortingLayerID;
        overlay.sortingOrder = main.sortingOrder + sortingOrderOffset;
        overlay.enabled = main.enabled; // acompanha o pisca de dano do PlayerHealth

        // Multiplica pelo alfa do sprite: acompanha o pisca do boss e a transparência da invulnerabilidade
        Color c = Color.black;
        c.a = intensity * maxDarkness * main.color.a;
        overlay.color = c;
    }

    private void EnsureOverlay()
    {
        if (overlay != null) return;

        GameObject go = new GameObject("MoveShadeOverlay");
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);

        overlay = go.AddComponent<SpriteRenderer>();
        overlay.maskInteraction = main.maskInteraction;
    }

    private Sprite[] GetVariants(Sprite source)
    {
        if (cache.TryGetValue(source, out Sprite[] variants)) return variants;

        variants = Bake(source);
        cache[source] = variants; // guarda também o "null", para não tentar de novo
        return variants;
    }

    // Cria (uma vez por sprite) duas cópias do contorno do sprite, pretas, com transparência em degradê
    private Sprite[] Bake(Sprite source)
    {
        try
        {
            Texture2D srcTex = source.texture;
            if (srcTex == null) return null;

            // Sprites empacotados em atlas de forma "Tight" ou rotacionada não são suportados
            if (source.packed && (source.packingMode == SpritePackingMode.Tight || source.packingRotation != SpritePackingRotation.None))
            {
                return null;
            }

            Rect r = source.textureRect;
            int w = Mathf.RoundToInt(r.width);
            int h = Mathf.RoundToInt(r.height);
            if (w <= 0 || h <= 0) return null;

            // Lê os pixels do sprite mesmo que a textura NÃO esteja com Read/Write ligado
            RenderTexture rt = RenderTexture.GetTemporary(srcTex.width, srcTex.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(srcTex, rt);

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;

            Texture2D copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
            copy.Apply();

            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] pixels = copy.GetPixels32();
            Destroy(copy);

            Color32[] darkLeft = new Color32[pixels.Length];
            Color32[] darkRight = new Color32[pixels.Length];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    byte alpha = pixels[i].a;
                    float t = w > 1 ? x / (float)(w - 1) : 1f;

                    darkRight[i] = new Color32(0, 0, 0, (byte)(alpha * Falloff(t)));
                    darkLeft[i] = new Color32(0, 0, 0, (byte)(alpha * Falloff(1f - t)));
                }
            }

            return new[]
            {
                MakeSprite(darkLeft, w, h, source, srcTex),
                MakeSprite(darkRight, w, h, source, srcTex)
            };
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[MoveDirectionShade] Não foi possível criar o degradê para o sprite '" + source.name +
                             "'. Usando o escurecimento simples. Detalhe: " + e.Message);
            return null;
        }
    }

    // 0 = sem escuro, 1 = escuro total; t vai de 0 (borda de trás) a 1 (borda da frente)
    private float Falloff(float t)
    {
        float normalized = Mathf.Clamp01((t - gradientStart) / Mathf.Max(0.01f, 1f - gradientStart));
        return Mathf.Pow(normalized, gradientPower);
    }

    private Sprite MakeSprite(Color32[] pixels, int w, int h, Sprite source, Texture2D srcTex)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = srcTex.filterMode;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(pixels);
        tex.Apply(false, true); // libera a cópia da CPU

        // Mesmo ponto de pivô e mesma escala do sprite original, para encaixar exatamente por cima
        Vector2 pivot = new Vector2(source.pivot.x / w, source.pivot.y / h);
        Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), pivot, source.pixelsPerUnit);

        created.Add(tex);
        created.Add(sprite);
        return sprite;
    }

    // ---------------- Modo UniformTint ----------------

    private void ApplyUniform(float intensity)
    {
        float brightness = Mathf.Lerp(1f, 1f - maxDarkness, intensity);

        // Mantém o alfa atual (pisca do boss, invulnerabilidade) e só mexe na cor
        Color c = main.color;
        c.r = baseColor.r * brightness;
        c.g = baseColor.g * brightness;
        c.b = baseColor.b * brightness;
        main.color = c;
    }

    private void OnDestroy()
    {
        // Libera as texturas e sprites criados por este script
        foreach (UnityEngine.Object obj in created)
        {
            if (obj != null) Destroy(obj);
        }
        created.Clear();
        cache.Clear();
    }
}
