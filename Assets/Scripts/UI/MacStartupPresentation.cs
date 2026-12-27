#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using MajdataCore;
using UnityEngine;

// View's part of the entrance animation after a start from the pet. The window is hidden before its
// first frame, renders normally, hands Edit a picture and fades in where Edit's overlay already shows
// that picture.
public sealed class MacStartupPresentation : MonoBehaviour
{
    // Edit asks long before this, or shows its own window without an animation.
    private const float LongestWait = 12f;
    private const int FramesAfterResize = 4, FramesToDisplay = 2;
    private static readonly string[] windowRequests = { "view-frame", "view-content", "view-title" };
    private static bool hidden;
    private string folder;
    private float started;
    private bool photographed, showing;

    // Unity creates its window later and shows it at once, so the window is hidden as it is ordered in.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Hide()
    {
        var session = AlphaSession.Current;
        if (session == null || session.IsBackgroundWorker || PreviewLink.IsEmbedded(session) || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MAJDATA_STARTUP_ORIGIN"))) return;
        var type = objc_getClass("PlayerWindow");
        if (type == IntPtr.Zero) return;
        var selector = sel_registerName("orderWindow:relativeTo:");
        orderOriginal = Marshal.GetDelegateForFunctionPointer<OrderWindow>(class_getMethodImplementation(type, selector));
        order = (window, name, place, other) =>
        {
            if (hiddenWindow == IntPtr.Zero) MacEntrance.Hide(hiddenWindow = window);
            orderOriginal(window, name, place, other);
        };
        File.WriteAllText(Path.Combine(session.DirectoryPath, MacEntrance.HiddenFile), "");
        class_replaceMethod(type, selector, Marshal.GetFunctionPointerForDelegate(order), "v@:qq");
        hidden = true;
    }

    private delegate void OrderWindow(IntPtr window, IntPtr selector, long place, long other);
    private static OrderWindow order, orderOriginal;
    // MacWindowBridge.Window() finds no window while the user hides the app.
    private static IntPtr hiddenWindow;
    private const string Runtime = "/usr/lib/libobjc.dylib";
    [DllImport(Runtime)] private static extern IntPtr objc_getClass(string name);
    [DllImport(Runtime)] private static extern IntPtr sel_registerName(string name);
    [DllImport(Runtime)] private static extern IntPtr class_getMethodImplementation(IntPtr type, IntPtr selector);
    [DllImport(Runtime)] private static extern IntPtr class_replaceMethod(IntPtr type, IntPtr selector, IntPtr implementation, string types);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        if (!hidden) return;
        var presentation = new GameObject("Startup presentation");
        DontDestroyOnLoad(presentation);
        presentation.AddComponent<MacStartupPresentation>();
    }

    private void Awake()
    {
        folder = AlphaSession.Current.DirectoryPath;
        started = Time.realtimeSinceStartup;
    }

    private void Update()
    {
        if (showing) return;
        var visibility = Time.realtimeSinceStartup - started > LongestWait || Screen.fullScreen ? 1 : RequestedVisibility();
        if (visibility >= 1)
        {
            showing = true;
            StartCoroutine(Show());
        }
        else if (visibility > 0) MacEntrance.SetAlpha(hiddenWindow, visibility);
        else if (!photographed && File.Exists(Path.Combine(folder, MacEntrance.CaptureFile)) &&
                 FindAnyObjectByType<HttpHandler>()?.HasEditorDisplaySettings == true)
        {
            photographed = true;
            StartCoroutine(Photograph());
        }
    }

    private double RequestedVisibility()
    {
        try { return MacEntrance.Visibility(File.ReadAllText(Path.Combine(folder, MacEntrance.ShowFile)), MacEntrance.Now); }
        catch (IOException) { return 0; }
    }

    private IEnumerator Photograph()
    {
        while (Array.Exists(windowRequests, name => File.Exists(Path.Combine(folder, name)))) yield return null;
        for (var frame = 0; frame < FramesAfterResize; frame++) yield return new WaitForEndOfFrame();
        var request = File.ReadAllText(Path.Combine(folder, MacEntrance.CaptureFile));
        while (!MacEntrance.MayCapture(request, MacEntrance.Now)) yield return new WaitForEndOfFrame();
        if (showing) yield break;
        var picture = MacWindowBridge.Photograph();
        var path = Path.Combine(folder, MacEntrance.PictureFile);
        Task.Run(() => picture.Write(path));
    }

    // Edit keeps its overlay until the file is gone, so that comes after the visible frame.
    private IEnumerator Show()
    {
        MacEntrance.Show(hiddenWindow);
        MacEntrance.Commit();
        for (var frame = 0; frame < FramesToDisplay; frame++) yield return new WaitForEndOfFrame();
        File.Delete(Path.Combine(folder, MacEntrance.HiddenFile));
        Destroy(gameObject);
    }
}
#endif
