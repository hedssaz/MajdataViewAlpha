#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using MajdataCore;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

// macOS does not let Edit move or raise another process's window. Edit drops requests into the
// session folder and View applies them to its own window. Frames are "x y width height" in
// points, measured from the top left corner of the primary display. View reports its own as
// "x y width height contentWidth contentHeight visible".
public sealed partial class MacWindowBridge : MonoBehaviour
{
    private const float PollInterval = 0.05f;
    private const int EditorGoneChecks = 3;
    private string folder;
    private string publishedFrame, lastFrame;
    private float nextPoll;

    // The bundle is an agent (LSUIElement), because a regular app takes the focus and a Dock tile
    // as soon as its process starts, which batch workers must not do. Everything else becomes regular.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void LeaveAgentMode()
    {
        const long regular = 0;
        if (AlphaSession.Current?.IsBackgroundWorker != true && !PreviewLink.IsEmbedded(AlphaSession.Current))
            SendLong(Application(), Selector("setActivationPolicy:"), regular);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        PreventAppNap();
        AllowOversizedRecording();
        // Unity's default is one worker per core. Every frame wakes all of them for a few microseconds
        // of culling, which cost 40 % of the processor time of an idle View.
        JobsUtility.JobWorkerCount = 2;
        if (AlphaSession.Current == null)
        {
            // Opened by hand: Launch Services does not bring an agent to the front.
            SendBool(Application(), Selector("activateIgnoringOtherApps:"), true);
            return;
        }
        var bridge = new GameObject("macOS window bridge");
        DontDestroyOnLoad(bridge);
        bridge.AddComponent<MacWindowBridge>();
    }

    private void Awake()
    {
        folder = AlphaSession.Current.DirectoryPath;
        StartCoroutine(QuitAfterEditor());
        if (!AlphaSession.Current.IsBackgroundWorker) return;
        // Batch workers render normally but stay off the screen.
        var window = Window();
        if (window == IntPtr.Zero) return;
        SendDouble(window, Selector("setAlphaValue:"), 0d);
        SendBool(window, Selector("setIgnoresMouseEvents:"), true);
    }

    // Nothing can control this View once its Edit is gone, whether that crashed, was killed or just exited.
    private IEnumerator QuitAfterEditor()
    {
        var manifest = Path.Combine(folder, "session.txt");
        var interval = new WaitForSecondsRealtime(1f);
        AlphaSession session = null;
        var written = DateTime.MinValue;
        var missing = 0;
        while (missing < EditorGoneChecks)
        {
            yield return interval;
            if (AlphaInstanceBadge.Recording) { missing = 0; continue; }
            try
            {
                var changed = File.GetLastWriteTimeUtc(manifest);
                if (changed != written)
                {
                    session = AlphaSession.Read(AlphaSession.Current.Id);
                    written = changed;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or TimeoutException or FormatException)
            {
                continue;
            }
            var registered = session != null && session.EditPid > 0;
            missing = registered && !AlphaSession.IsProcess(session.EditPid, session.EditStart) ? missing + 1 : 0;
        }
        UnityEngine.Application.Quit();
    }

    private IEnumerator Start()
    {
        while (Camera.main == null || GameObject.Find("Background") == null ||
               FindAnyObjectByType<HttpHandler>()?.ReadyForEditor != true) yield return null;
        PublishFrame();
        using var process = Process.GetCurrentProcess();
        File.WriteAllText(Path.Combine(folder, "view-ready"), process.Id.ToString(CultureInfo.InvariantCulture));
        if (File.Exists(Path.Combine(folder, PreviewLink.FullScreenFile))) StartCoroutine(VisitFullScreen());
    }

    // The preview has left Edit's window only to fill the screen, and goes back there afterwards.
    private IEnumerator VisitFullScreen()
    {
        SendBool(Application(), Selector("activateIgnoringOtherApps:"), true);
        if (!Screen.fullScreen) FindAnyObjectByType<ToggleFullScreen>().ToggleFullscreen();
        while (!Screen.fullScreen) yield return null;
        while (Screen.fullScreen) yield return null;
        File.WriteAllText(Path.Combine(folder, PreviewLink.ReturnFile), "");
    }

    private void Update()
    {
        if (Time.unscaledTime < nextPoll) return;
        nextPoll = Time.unscaledTime + PollInterval;
        foreach (var request in new[] { "view-frame", "view-content", "view-title", "view-activate", "view-below", "view-close" })
        {
            var path = Path.Combine(folder, request);
            if (!File.Exists(path)) continue;
            string value;
            try { value = File.ReadAllText(path); File.Delete(path); }
            catch (IOException) { continue; }
            Apply(request, value);
        }
        PublishFrame();
        PresentLikeEditor();
    }

    // Edit's window shows a frame as soon as it is ready. While this one waited for the display instead,
    // the window server served the two unevenly and both fell from 120 to about 110 frames per second.
    // Unity still paces the frames, and turns the wait back on whenever vSyncCount changes.
    private static void PresentLikeEditor()
    {
        var layer = MetalLayer(Send(Send(Window(), Selector("contentView")), Selector("layer")));
        // A full screen window may bypass the window server, and then only the wait prevents tearing.
        if (layer != IntPtr.Zero && SendIsTrue(layer, Selector("displaySyncEnabled")) != Screen.fullScreen)
            SendBool(layer, Selector("setDisplaySyncEnabled:"), Screen.fullScreen);
    }

    private static IntPtr MetalLayer(IntPtr layer)
    {
        if (layer == IntPtr.Zero || SendIsKind(layer, Selector("isKindOfClass:"), objc_getClass("CAMetalLayer"))) return layer;
        var children = Send(layer, Selector("sublayers"));
        var count = SendCount(children, Selector("count"));
        for (ulong index = 0; index < count; index++)
            if (MetalLayer(SendIndex(children, Selector("objectAtIndex:"), index)) is var found && found != IntPtr.Zero) return found;
        return IntPtr.Zero;
    }

    private static void Apply(string request, string value)
    {
        var window = Window();
        if (request == "view-close") { UnityEngine.Application.Quit(); return; }
        if (window == IntPtr.Zero) return;
        if (request == "view-title")
            SendObject(window, Selector("setTitle:"), Text(value));
        else if (request == "view-activate")
        {
            if (AlphaSession.Current.IsBackgroundWorker || embedded) return;
            SendBool(Application(), Selector("activateIgnoringOtherApps:"), true);
            SendObject(window, Selector("makeKeyAndOrderFront:"), IntPtr.Zero);
        }
        else if (request == "view-below")
        {
            const long below = -1;
            if (AlphaSession.Current.IsBackgroundWorker || embedded || Screen.fullScreen || !long.TryParse(value, out var editor)) return;
            OrderWindow(window, Selector("orderWindow:relativeTo:"), below, editor);
        }
        else if (!AlphaInstanceBadge.Recording && !embedded && TryParse(value, out var frame))
        {
            frame.Y = PrimaryHeight() - frame.Y - frame.Height;
            if (request == "view-content")
            {
                var top = frame.Y + frame.Height;
                frame = SendRectForRect(window, Selector("frameRectForContentRect:"), frame);
                frame.Y = top - frame.Height;
            }
            SetFrame(window, Selector("setFrame:display:"), frame, true);
        }
    }

    private void PublishFrame()
    {
        const ulong visible = 2;
        var window = Window();
        if (window != IntPtr.Zero)
        {
            var frame = SendRect(window, Selector("frame"));
            var content = SendRectForRect(window, Selector("contentRectForFrameRect:"), frame);
            lastFrame = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4} {5}",
                frame.X, PrimaryHeight() - frame.Y - frame.Height, frame.Width, frame.Height, content.Width, content.Height);
        }
        if (lastFrame == null) return;
        // Edit paces its frames differently while nothing of this window can be seen.
        var seen = !embedded && window != IntPtr.Zero && (SendCount(window, Selector("occlusionState")) & visible) != 0;
        Publish(lastFrame + (seen ? " 1" : " 0"));
    }

    private void OnApplicationQuit()
    {
        if (lastFrame != null) Publish(lastFrame + " 0");
    }

    private void Publish(string text)
    {
        if (text == publishedFrame) return;
        try { File.WriteAllText(Path.Combine(folder, "view-window"), text); publishedFrame = text; }
        catch (IOException) { }
    }

    private static bool TryParse(string value, out CocoaRect frame)
    {
        frame = default;
        var parts = value.Split(' ');
        return parts.Length == 4 && Number(parts[0], out frame.X) && Number(parts[1], out frame.Y) &&
               Number(parts[2], out frame.Width) && Number(parts[3], out frame.Height) &&
               frame.Width >= 100 && frame.Height >= 100;
    }

    private static bool Number(string text, out double number) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);

    // Unity throttles with the app when View sits behind Edit, which stalls preview replies.
    private static void PreventAppNap()
    {
        const ulong userInitiatedAllowingIdleSleep = 0x00EFFFFF, latencyCritical = 0xFF00000000;
        var info = Send(objc_getClass("NSProcessInfo"), Selector("processInfo"));
        var activity = BeginActivity(info, Selector("beginActivityWithOptions:reason:"),
            userInitiatedAllowingIdleSleep | latencyCritical, Text("Chart preview"));
        Send(activity, Selector("retain"));
    }

    private delegate CocoaRect ConstrainFrame(IntPtr window, IntPtr selector, CocoaRect frame, IntPtr screen);
    private static ConstrainFrame constrain, constrainOriginal;

    // AppKit shrinks titled windows to the screen, which would crop portrait and 4K recordings.
    private static void AllowOversizedRecording()
    {
        var window = Window();
        if (window == IntPtr.Zero) return;
        var type = object_getClass(window);
        var selector = Selector("constrainFrameRect:toScreen:");
        var method = class_getInstanceMethod(type, selector);
        constrainOriginal = Marshal.GetDelegateForFunctionPointer<ConstrainFrame>(method_getImplementation(method));
        constrain = (target, name, frame, screen) =>
            AlphaInstanceBadge.Recording ? frame : constrainOriginal(target, name, frame, screen);
        class_replaceMethod(type, selector, Marshal.GetFunctionPointerForDelegate(constrain), method_getTypeEncoding(method));
    }

    internal static MacWindowPicture Photograph()
    {
        var window = Window();
        var frame = SendRect(window, Selector("frame"));
        return MacEntrance.Photograph(window, frame.X, PrimaryHeight() - frame.Y - frame.Height, frame.Width, frame.Height);
    }

    internal static IntPtr Window()
    {
        if (embeddedWindow != IntPtr.Zero) return embeddedWindow;
        var windows = Send(Application(), Selector("windows"));
        var count = SendCount(windows, Selector("count"));
        var best = IntPtr.Zero;
        var area = 0d;
        for (ulong index = 0; index < count; index++)
        {
            var window = SendIndex(windows, Selector("objectAtIndex:"), index);
            if (!SendIsTrue(window, Selector("isVisible"))) continue;
            var frame = SendRect(window, Selector("frame"));
            if (frame.Width * frame.Height <= area) continue;
            area = frame.Width * frame.Height;
            best = window;
        }
        return best;
    }

    private static double PrimaryHeight()
    {
        var screens = Send(objc_getClass("NSScreen"), Selector("screens"));
        return SendRect(SendIndex(screens, Selector("objectAtIndex:"), 0), Selector("frame")).Height;
    }

    private static IntPtr Application() => Send(objc_getClass("NSApplication"), Selector("sharedApplication"));
    private static IntPtr Selector(string name) => sel_registerName(name);
    private static IntPtr Text(string value) =>
        SendText(objc_getClass("NSString"), Selector("stringWithUTF8String:"), System.Text.Encoding.UTF8.GetBytes(value + "\0"));

    [StructLayout(LayoutKind.Sequential)]
    private struct CocoaRect { public double X, Y, Width, Height; }

    private const string Runtime = "/usr/lib/libobjc.dylib";
    [DllImport(Runtime)] private static extern IntPtr objc_getClass(string name);
    [DllImport(Runtime)] private static extern IntPtr sel_registerName(string name);
    [DllImport(Runtime)] private static extern IntPtr object_getClass(IntPtr target);
    [DllImport(Runtime)] private static extern IntPtr class_getInstanceMethod(IntPtr type, IntPtr selector);
    [DllImport(Runtime)] private static extern IntPtr method_getImplementation(IntPtr method);
    [DllImport(Runtime)] private static extern IntPtr method_getTypeEncoding(IntPtr method);
    [DllImport(Runtime)] private static extern IntPtr class_replaceMethod(IntPtr type, IntPtr selector, IntPtr implementation, IntPtr encoding);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr target, IntPtr selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr SendText(IntPtr target, IntPtr selector, byte[] value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr SendIndex(IntPtr target, IntPtr selector, ulong index);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern ulong SendCount(IntPtr target, IntPtr selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SendIsTrue(IntPtr target, IntPtr selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SendIsKind(IntPtr target, IntPtr selector, IntPtr type);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SendObject(IntPtr target, IntPtr selector, IntPtr value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SendLong(IntPtr target, IntPtr selector, long value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void OrderWindow(IntPtr target, IntPtr selector, long place, long other);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SendDouble(IntPtr target, IntPtr selector, double value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern void SendBool(IntPtr target, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern CocoaRect SendRect(IntPtr target, IntPtr selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern CocoaRect SendRectForRect(IntPtr target, IntPtr selector, CocoaRect value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern void SetFrame(IntPtr target, IntPtr selector, CocoaRect value, [MarshalAs(UnmanagedType.I1)] bool display);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern IntPtr BeginActivity(IntPtr target, IntPtr selector, ulong options, IntPtr reason);
}
#endif
