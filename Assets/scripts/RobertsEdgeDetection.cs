using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;

public class RobertsEdgeDetection : MonoBehaviour
{
    [Header("=== UI References ===")]
    public RawImage displayOutput;
    public RawImage displayInput;
    public Text     txtStatus;
    public Button   btnWebcam;
    public Button   btnLoadImage;
    public Button   btnToggleMode;
    public Slider   sliderThreshold;
    public Text     txtThresholdValue;

    [Header("=== Settings ===")]
    [Range(0f, 1f)]
    public float edgeThreshold = 0.1f;

    private int          currentMode = 0;
    private WebCamTexture webcamTexture;
    private Texture2D    processedTexture;
    private Texture2D    loadedSourceTexture;
    private bool         isWebcamActive = false;

    // ── Windows Native File Dialog (P/Invoke) ─────────────────────────────

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private class OpenFileName
    {
        public int    structSize    = 0;
        public IntPtr dlgOwner     = IntPtr.Zero;
        public IntPtr instance     = IntPtr.Zero;
        public string filter       = null;
        public string customFilter = null;
        public int    maxCustFilter = 0;
        public int    filterIndex  = 0;
        public string file         = null;
        public int    maxFile      = 0;
        public string fileTitle    = null;
        public int    maxFileTitle = 0;
        public string initialDir   = null;
        public string title        = null;
        public int    flags        = 0;
        public short  fileOffset   = 0;
        public short  fileExtension = 0;
        public string defExt       = null;
        public IntPtr custData     = IntPtr.Zero;
        public IntPtr hook         = IntPtr.Zero;
        public string templateName = null;
        public IntPtr reservedPtr  = IntPtr.Zero;
        public int    reservedInt  = 0;
        public int    flagsEx      = 0;
    }

    [DllImport("comdlg32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool GetOpenFileName([In, Out] OpenFileName ofn);

    // ── Unity Lifecycle ───────────────────────────────────────────────────

    void Start()
    {
        if (btnWebcam    != null) btnWebcam.onClick.AddListener(OnClickWebcam);
        if (btnLoadImage != null) btnLoadImage.onClick.AddListener(OnClickLoadImage);
        if (btnToggleMode != null) btnToggleMode.onClick.AddListener(OnClickToggleMode);

        if (sliderThreshold != null)
        {
            sliderThreshold.minValue = 0f;
            sliderThreshold.maxValue = 1f;
            sliderThreshold.value    = edgeThreshold;
            sliderThreshold.onValueChanged.AddListener(OnThresholdChanged);
        }

        UpdateThresholdLabel();
        SetStatus("Siap! Pilih Webcam atau Load Gambar.");
    }

    void Update()
    {
        if (isWebcamActive && webcamTexture != null && webcamTexture.didUpdateThisFrame)
            ProcessWebcamFrame();
    }

    // ── Button Handlers ───────────────────────────────────────────────────

    void OnClickWebcam()
    {
        StopWebcam();
        webcamTexture = new WebCamTexture();
        webcamTexture.Play();
        isWebcamActive      = true;
        loadedSourceTexture = null;
        SetStatus("Webcam aktif - Roberts operator berjalan realtime!");
    }

    void OnClickLoadImage()
    {
        StopWebcam();

        OpenFileName ofn = new OpenFileName();
        ofn.structSize   = Marshal.SizeOf(ofn);
        ofn.filter       = "Image Files\0*.jpg;*.jpeg;*.png;*.bmp\0All Files\0*.*\0";
        ofn.file         = new string(new char[256]);
        ofn.maxFile      = ofn.file.Length;
        ofn.fileTitle    = new string(new char[64]);
        ofn.maxFileTitle = ofn.fileTitle.Length;
        ofn.initialDir   = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        ofn.title        = "Pilih Gambar";
        ofn.flags        = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000200 | 0x00000008;

        if (GetOpenFileName(ofn))
            StartCoroutine(LoadImageFromPath(ofn.file));
        else
            SetStatus("Tidak ada gambar dipilih.");
    }

    void OnClickToggleMode()
    {
        currentMode = (currentMode + 1) % 3;
        if      (currentMode == 0) SetStatus("Mode: Grayscale Edge");
        else if (currentMode == 1) SetStatus("Mode: Overlay");
        else                       SetStatus("Mode: Inverted Edge");

        if (!isWebcamActive && loadedSourceTexture != null)
            ApplyRobertsToTexture(loadedSourceTexture);
    }

    void OnThresholdChanged(float value)
    {
        edgeThreshold = value;
        UpdateThresholdLabel();
        if (!isWebcamActive && loadedSourceTexture != null)
            ApplyRobertsToTexture(loadedSourceTexture);
    }

    // ── Webcam Processing ─────────────────────────────────────────────────

    void ProcessWebcamFrame()
    {
        int w = webcamTexture.width;
        int h = webcamTexture.height;

        if (processedTexture == null || processedTexture.width != w || processedTexture.height != h)
            processedTexture = new Texture2D(w, h, TextureFormat.RGB24, false);

        Color[] pixels = webcamTexture.GetPixels();
        Color[] result = ComputeRoberts(pixels, w, h);

        processedTexture.SetPixels(result);
        processedTexture.Apply();

        if (displayInput  != null) displayInput.texture  = webcamTexture;
        if (displayOutput != null) displayOutput.texture = processedTexture;
    }

    // ── Load Image File ───────────────────────────────────────────────────

    IEnumerator LoadImageFromPath(string path)
    {
        SetStatus("Memuat gambar...");
        yield return null;

        byte[]    bytes = File.ReadAllBytes(path);
        Texture2D tex   = new Texture2D(2, 2);

        if (!tex.LoadImage(bytes))
        {
            SetStatus("Gagal memuat gambar!");
            yield break;
        }

        loadedSourceTexture = tex;
        if (displayInput != null) displayInput.texture = loadedSourceTexture;

        ApplyRobertsToTexture(loadedSourceTexture);
        SetStatus("Gambar: " + Path.GetFileName(path));
    }

    void ApplyRobertsToTexture(Texture2D tex)
    {
        Color[] pixels = tex.GetPixels();
        Color[] result = ComputeRoberts(pixels, tex.width, tex.height);

        if (processedTexture == null ||
            processedTexture.width  != tex.width ||
            processedTexture.height != tex.height)
            processedTexture = new Texture2D(tex.width, tex.height, TextureFormat.RGB24, false);

        processedTexture.SetPixels(result);
        processedTexture.Apply();
        if (displayOutput != null) displayOutput.texture = processedTexture;
    }

    // ── Roberts Operator Core ─────────────────────────────────────────────
    //
    //  Langkah 1 : RGB -> Grayscale  (Y = 0.299R + 0.587G + 0.114B)
    //  Langkah 2 : Kernel Roberts 2x2
    //              Gx = I(x,y)   - I(x+1, y+1)
    //              Gy = I(x+1,y) - I(x,   y+1)
    //  Langkah 3 : Magnitude = sqrt(Gx^2 + Gy^2)
    //  Langkah 4 : Output sesuai mode

    Color[] ComputeRoberts(Color[] pixels, int width, int height)
    {
        float[] gray = new float[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
            gray[i] = pixels[i].r * 0.299f + pixels[i].g * 0.587f + pixels[i].b * 0.114f;

        Color[] output = new Color[pixels.Length];

        for (int y = 0; y < height - 1; y++)
        {
            for (int x = 0; x < width - 1; x++)
            {
                int p00 = y * width + x;
                int p10 = y * width + (x + 1);
                int p01 = (y + 1) * width + x;
                int p11 = (y + 1) * width + (x + 1);

                float Gx = gray[p00] - gray[p11];
                float Gy = gray[p10] - gray[p01];

                float magnitude = Mathf.Clamp01(Mathf.Sqrt(Gx * Gx + Gy * Gy));
                if (magnitude < edgeThreshold) magnitude = 0f;

                output[p00] = GetOutputColor(magnitude, pixels[p00]);
            }
        }

        return output;
    }

    Color GetOutputColor(float magnitude, Color original)
    {
        if (currentMode == 0)
            return new Color(magnitude, magnitude, magnitude);
        else if (currentMode == 1)
            return Color.Lerp(original, new Color(magnitude, magnitude, magnitude), magnitude);
        else
        {
            float inv = 1f - magnitude;
            return new Color(inv, inv, inv);
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    void StopWebcam()
    {
        if (webcamTexture != null) { webcamTexture.Stop(); Destroy(webcamTexture); webcamTexture = null; }
        isWebcamActive = false;
    }

    void SetStatus(string msg)
    {
        if (txtStatus != null) txtStatus.text = msg;
        Debug.Log("[Roberts] " + msg);
    }

    void UpdateThresholdLabel()
    {
        if (txtThresholdValue != null)
            txtThresholdValue.text = "Threshold: " + edgeThreshold.ToString("F2");
    }

    void OnDestroy() { StopWebcam(); }
}
