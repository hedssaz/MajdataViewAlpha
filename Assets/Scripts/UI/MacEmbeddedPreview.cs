#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using MajdataCore;
using UnityEngine;
using UnityEngine.SceneManagement;

// In the one-window mode the picture is shown by Edit and this program's own window stays out of sight.
// Each finished frame is copied, on the GPU, into an IOSurface that Edit reads (see PreviewLink.cs).
public sealed partial class MacWindowBridge
{
    private static bool embedded;
    private static IntPtr embeddedWindow;

    private delegate void Order(IntPtr window, IntPtr selector, long place, long other);
    private delegate void Show(IntPtr window, IntPtr selector, IntPtr sender);
    private static Order ignoreOrder;
    private static Show ignoreShow;

    // Unity draws at its full rate without a window on the screen, and the window server has nothing to do for it.
    // Unity creates the window after this and wants to show it at once.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void KeepWindowAway()
    {
        if (!PreviewLink.IsEmbedded(AlphaSession.Current)) return;
        var type = objc_getClass("PlayerWindow");
        ignoreOrder = (window, _, _, _) => embeddedWindow = window;
        ignoreShow = (window, _, _) => embeddedWindow = window;
        var order = Selector("orderWindow:relativeTo:");
        class_replaceMethod(type, order, Marshal.GetFunctionPointerForDelegate(ignoreOrder), method_getTypeEncoding(class_getInstanceMethod(type, order)));
        foreach (var name in new[] { "makeKeyAndOrderFront:", "orderFront:" })
        {
            var show = Selector(name);
            class_replaceMethod(type, show, Marshal.GetFunctionPointerForDelegate(ignoreShow), method_getTypeEncoding(class_getInstanceMethod(type, show)));
        }
    }

    // False while View has a window of its own, whose full screen it can manage itself.
    internal static bool AskForFullScreen()
    {
        if (embedded) EmbeddedPreview.AskForFullScreen();
        return embedded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
    private static void StartEmbedded()
    {
        if (!PreviewLink.IsEmbedded(AlphaSession.Current)) return;
        embedded = true;
        var preview = new GameObject("Embedded preview");
        DontDestroyOnLoad(preview);
        preview.AddComponent<EmbeddedPreview>();
    }

    // Unity counts a click as new only until the end of the frame in which it arrives here, so everyone else, the
    // buttons first of all, has to run later.
    [DefaultExecutionOrder(-32000)]
    private sealed class EmbeddedPreview : MonoBehaviour
    {
        // Widths and heights of the surfaces are multiples of this, so that dragging a divider rarely needs new ones.
        private const int Step = 256;
        private const int BlackFrames = 2, FramesPerSize = 6;

        private static EmbeddedPreview current;
        private static Commit commit, commitOriginal;
        private static RenderEvent captured;
        private readonly Surface[] surfaces = new Surface[PreviewLink.Slots];
        private readonly BlockingCollection<PreviewLink.Frame> drawn = new();
        private PreviewLink link;
        private uint own, editor;
        private IntPtr device, finished;
        private long number;
        private int buttons, resizedAt = -FramesPerSize;

        private struct Surface { public IntPtr Memory, Texture; public ulong Format; public int Width, Height; public long Id; }
        private delegate void Commit(IntPtr buffer, IntPtr selector);
        private delegate void RenderEvent(int id);
        private RenderTexture capture;
        private IntPtr captureTexture;
        // From the main thread to the render thread, one for each render event.
        private readonly ConcurrentQueue<IntPtr> captures = new();
        // Counts the events since the last commit, and belongs to the render thread.
        [ThreadStatic] private static int capturesReady;

        private void Awake()
        {
            current = this;
            link = new PreviewLink(AlphaSession.Current);
            link.Reset();
            // Unique among all the Views that this Edit will have.
            number = PreviewLink.Now;
            own = PreviewLink.NewPort();
            FollowCommands();
            AcceptPointer();
            SceneManager.sceneLoaded += (_, _) => HideWindowButtons();
            new Thread(PublishFinished) { IsBackground = true, Priority = System.Threading.ThreadPriority.Highest }.Start();
        }

        // The size is up to Edit here. Full screen remains, see ToggleFullScreen.
        private static void HideWindowButtons()
        {
            foreach (var button in FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude))
                for (var call = 0; call < button.onClick.GetPersistentEventCount(); call++)
                    if (button.onClick.GetPersistentMethodName(call) == nameof(ToggleFullScreen.DisplayDropdown)) button.gameObject.SetActive(false);
        }

        internal static void AskForFullScreen() { if (current.editor != 0) PreviewLink.SendFullScreen(current.editor); }

        // Unity takes clicks only for the active program and its key window, which here is always Edit, and asks AppKit
        // where the pointer is. With these answers the events in Dispatch work like real ones, and so does UnityEngine.Input.
        private static void AcceptPointer()
        {
            var program = Application();
            yes = (_, _) => true;
            where = (_, _) => pointer;
            which = (_, _) => button;
            Answer(object_getClass(program), "isActive", yes);
            Answer(object_getClass(embeddedWindow), "isKeyWindow", yes);
            Answer(object_getClass(embeddedWindow), "mouseLocationOutsideOfEventStream", where);
            // AppKit has no way to make an event for the right button that says so.
            Answer(objc_getClass("NSEvent"), "buttonNumber", which);
            SendObject(Send(program, Selector("delegate")), Selector("applicationDidBecomeActive:"), IntPtr.Zero);
        }

        private static void Answer(IntPtr type, string name, Delegate answer)
        {
            var selector = Selector(name);
            class_replaceMethod(type, selector, Marshal.GetFunctionPointerForDelegate(answer), method_getTypeEncoding(class_getInstanceMethod(type, selector)));
        }

        [return: MarshalAs(UnmanagedType.I1)] private delegate bool Yes(IntPtr target, IntPtr selector);
        private delegate CocoaPoint Where(IntPtr target, IntPtr selector);
        [StructLayout(LayoutKind.Sequential)] private struct CocoaPoint { public double X, Y; }
        private delegate long Which(IntPtr target, IntPtr selector);
        private static Which which;
        private static long button;
        private static Yes yes;
        private static Where where;
        // In points from the bottom left of View's window.
        private static CocoaPoint pointer;

        // Unity offers its command buffers only to native plugins. The render event below marks the place behind the
        // capture, and the next buffer that the render thread commits takes the copy along. Edit must not see
        // a picture before the GPU has finished it, and only a command buffer can say when that is.
        private void FollowCommands()
        {
            device = MTLCreateSystemDefaultDevice();
            finished = Send(device, Selector("newSharedEvent"));
            var queue = Send(device, Selector("newCommandQueue"));
            var type = object_getClass(Send(queue, Selector("commandBuffer")));
            Send(queue, Selector("release"));
            var selector = Selector("commit");
            var method = class_getInstanceMethod(type, selector);
            commitOriginal = Marshal.GetDelegateForFunctionPointer<Commit>(method_getImplementation(method));
            commit = Committing;
            captured = _ => capturesReady++;
            class_replaceMethod(type, selector, Marshal.GetFunctionPointerForDelegate(commit), method_getTypeEncoding(method));
        }

        private static void Committing(IntPtr buffer, IntPtr selector)
        {
            for (; capturesReady > 0; capturesReady--)
            {
                try { if (current.captures.TryDequeue(out var texture)) current.Copy(buffer, texture); }
                catch (Exception error) { Debug.LogException(error); }
            }
            commitOriginal(buffer, selector);
        }

        // The end of the frame comes after the filters and every overlay; exports read the picture there, too.
        private IEnumerator Start()
        {
            var frameEnd = new WaitForEndOfFrame();
            var notify = Marshal.GetFunctionPointerForDelegate(captured);
            while (true)
            {
                yield return frameEnd;
                if (capture == null || capture.width != Screen.width || capture.height != Screen.height)
                {
                    if (capture != null) { capture.Release(); Destroy(capture); }
                    capture = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.BGRA32);
                    capture.Create();
                    captureTexture = capture.GetNativeTexturePtr();
                    resizedAt = Time.frameCount;
                }
                // Unity's first pictures of another size are black.
                if (Time.frameCount - resizedAt < BlackFrames) continue;
                ScreenCapture.CaptureScreenshotIntoRenderTexture(capture);
                captures.Enqueue(captureTexture);
                GL.IssuePluginEvent(notify, 0);
            }
        }

        private void Copy(IntPtr buffer, IntPtr texture)
        {
            var width = (int)SendCount(texture, Selector("width"));
            var height = (int)SendCount(texture, Selector("height"));
            var format = SendCount(texture, Selector("pixelFormat"));
            var slot = FreeSlot();
            if (slot < 0) return;
            ref var surface = ref surfaces[slot];
            if (surface.Width < width || surface.Height < height || surface.Width >= width + 2 * Step || surface.Height >= height + 2 * Step ||
                surface.Format != format)
            {
                Release(surface);
                surface = default;
                if (!TryCreate(slot, (width + Step - 1) / Step * Step, (height + Step - 1) / Step * Step, format, out surface)) return;
            }
            var frame = new PreviewLink.Frame { Number = ++number, Slot = slot, Surface = surface.Id, Width = width, Height = height };
            var encoder = Send(buffer, Selector("blitCommandEncoder"));
            CopyTexture(encoder, Selector("copyFromTexture:sourceSlice:sourceLevel:sourceOrigin:sourceSize:toTexture:destinationSlice:destinationLevel:destinationOrigin:"),
                texture, 0, 0, default, new Extent { X = (ulong)width, Y = (ulong)height, Z = 1 }, surface.Texture, 0, 0, default);
            Send(encoder, Selector("endEncoding"));
            Signal(buffer, Selector("encodeSignalEvent:value:"), finished, (ulong)frame.Number);
            drawn.Add(frame);
        }

        // The slot whose picture is oldest among those that nobody uses.
        private int FreeSlot()
        {
            var newest = link.Newest;
            var best = -1;
            for (var slot = 0; slot < surfaces.Length; slot++)
            {
                if (newest != 0 && (newest & 0xFF) == slot || Volatile.Read(ref pending[slot]) != 0 || best >= 0 && lastUsed[best] <= lastUsed[slot]) continue;
                link.Withdraw(slot);
                if (surfaces[slot].Memory == IntPtr.Zero || !PreviewLink.InUse(surfaces[slot].Memory)) best = slot;
            }
            if (best < 0) return best;
            lastUsed[best] = ++number;
            pending[best] = 1;
            return best;
        }
        private readonly long[] lastUsed = new long[PreviewLink.Slots];
        private readonly int[] pending = new int[PreviewLink.Slots];

        private bool TryCreate(int slot, int width, int height, ulong format, out Surface surface)
        {
            surface = new Surface { Width = width, Height = height, Format = format, Id = ++number };
            var properties = Send(objc_getClass("NSMutableDictionary"), Selector("dictionary"));
            foreach (var (name, value) in new[] { ("IOSurfaceWidth", width), ("IOSurfaceHeight", height), ("IOSurfaceBytesPerElement", 4), ("IOSurfacePixelFormat", 0x42475241) })
                SendPair(properties, Selector("setObject:forKey:"),
                    SendIndex(objc_getClass("NSNumber"), Selector("numberWithLong:"), (ulong)value), Text(name));
            surface.Memory = IOSurfaceCreate(properties);
            var descriptor = DescribeTexture(objc_getClass("MTLTextureDescriptor"),
                Selector("texture2DDescriptorWithPixelFormat:width:height:mipmapped:"), format, (ulong)width, (ulong)height, false);
            surface.Texture = TextureOf(device, Selector("newTextureWithDescriptor:iosurface:plane:"), descriptor, surface.Memory, 0);
            var frame = new PreviewLink.Frame { Slot = slot, Surface = surface.Id, Width = width, Height = height };
            if (editor == 0) editor = link.FindEditor();
            if (editor != 0 && !greeted) greeted = PreviewLink.SendHello(editor, own);
            if (surface.Texture != IntPtr.Zero && greeted)
            {
                var port = PreviewLink.PortOf(surface.Memory);
                if (PreviewLink.SendSurface(editor, port, frame)) return true;
                PreviewLink.Release(port);
            }
            Release(surface);
            surface = default;
            Volatile.Write(ref pending[slot], 0);
            return false;
        }
        private bool greeted;

        private static void Release(Surface surface)
        {
            if (surface.Texture != IntPtr.Zero) Send(surface.Texture, Selector("release"));
            if (surface.Memory != IntPtr.Zero) CFRelease(surface.Memory);
        }

        private void PublishFinished()
        {
            foreach (var frame in drawn.GetConsumingEnumerable())
            {
                while (!WaitForEvent(finished, Selector("waitUntilSignaledValue:timeoutMS:"), (ulong)frame.Number, 1000)) { }
                link.Publish(frame);
                PreviewLink.SendFinished(editor);
                Volatile.Write(ref pending[frame.Slot], 0);
            }
        }

        private void Update()
        {
            Resize(embeddedWindow);
            while (link.TryReceive(out var input)) Dispatch(embeddedWindow, input);
        }

        private void Resize(IntPtr window)
        {
            var (width, height) = link.Wanted;
            if (width < 100 || height < 100 || width == Screen.width && height == Screen.height || AlphaInstanceBadge.Recording || Time.captureFramerate != 0) return;
            // Leaves some frames in between that can be shown while a divider is being dragged.
            if (Time.frameCount - resizedAt < FramesPerSize) return;
            var scale = SendScale(window, Selector("backingScaleFactor"));
            var frame = SendRect(window, Selector("frame"));
            var content = SendRectForRect(window, Selector("frameRectForContentRect:"),
                new CocoaRect { X = frame.X, Y = frame.Y, Width = width / scale, Height = height / scale });
            SetFrame(window, Selector("setFrame:display:"), content, true);
        }

        private void Dispatch(IntPtr window, in PreviewLink.Input input)
        {
            const ulong leftDown = 1, leftUp = 2, rightDown = 3, rightUp = 4, moved = 5, leftDragged = 6, rightDragged = 7;
            if (input.Kind is PreviewLink.Pointer.Down) buttons |= 1 << input.Button;
            if (input.Kind is PreviewLink.Pointer.Up) buttons &= ~(1 << input.Button);
            var (type, action) = input.Kind switch
            {
                PreviewLink.Pointer.Down => input.Button == 0 ? (leftDown, "mouseDown:") : (rightDown, "rightMouseDown:"),
                PreviewLink.Pointer.Up => input.Button == 0 ? (leftUp, "mouseUp:") : (rightUp, "rightMouseUp:"),
                _ => (buttons & 1) != 0 ? (leftDragged, "mouseDragged:") : (buttons & 2) != 0 ? (rightDragged, "rightMouseDragged:") : (moved, "mouseMoved:")
            };
            var content = SendRectForRect(window, Selector("contentRectForFrameRect:"), SendRect(window, Selector("frame")));
            pointer = new CocoaPoint { X = input.X * content.Width, Y = (1 - input.Y) * content.Height };
            var happened = MouseEvent(objc_getClass("NSEvent"),
                Selector("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
                type, pointer.X, pointer.Y, (ulong)input.Modifiers, PreviewLink.Now / 1e9,
                (long)SendCount(window, Selector("windowNumber")), IntPtr.Zero, 0, 1, buttons != 0 ? 1f : 0f);
            button = input.Kind is PreviewLink.Pointer.Move ? (buttons & 1) == 0 && buttons != 0 ? 1 : 0 : input.Button;
            // A window that is not on the screen passes no clicks on to its view.
            SendObject(Send(window, Selector("contentView")), Selector(action), happened);
        }

        [StructLayout(LayoutKind.Sequential)] private struct Extent { public ulong X, Y, Z; }

        private const string Metal = "/System/Library/Frameworks/Metal.framework/Metal", Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        [DllImport(Metal)] private static extern IntPtr MTLCreateSystemDefaultDevice();
        [DllImport("/System/Library/Frameworks/IOSurface.framework/IOSurface")] private static extern IntPtr IOSurfaceCreate(IntPtr properties);
        [DllImport(Foundation)] private static extern void CFRelease(IntPtr target);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SendPair(IntPtr target, IntPtr selector, IntPtr value, IntPtr key);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern double SendScale(IntPtr target, IntPtr selector);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")]
        private static extern IntPtr DescribeTexture(IntPtr target, IntPtr selector, ulong format, ulong width, ulong height, [MarshalAs(UnmanagedType.I1)] bool mipmapped);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr TextureOf(IntPtr target, IntPtr selector, IntPtr descriptor, IntPtr surface, ulong plane);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")]
        private static extern void CopyTexture(IntPtr target, IntPtr selector, IntPtr source, ulong sourceSlice, ulong sourceLevel, Extent sourceOrigin,
            Extent size, IntPtr destination, ulong destinationSlice, ulong destinationLevel, Extent destinationOrigin);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void Signal(IntPtr target, IntPtr selector, IntPtr shared, ulong value);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool WaitForEvent(IntPtr target, IntPtr selector, ulong value, ulong milliseconds);
        [DllImport(Runtime, EntryPoint = "objc_msgSend")]
        private static extern IntPtr MouseEvent(IntPtr target, IntPtr selector, ulong type, double x, double y, ulong modifiers, double time,
            long window, IntPtr context, long number, long clicks, float pressure);
    }
}
#endif
