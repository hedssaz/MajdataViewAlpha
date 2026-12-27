#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using MajdataCore;
using UnityEngine;
using UnityEngine.LowLevel;

// In the one-window mode the picture is shown by Edit and this program's own window stays out of sight.
// Each finished frame is copied, on the GPU, into an IOSurface that Edit reads (see PreviewLink.cs).
public sealed partial class MacWindowBridge
{
    private static bool embedded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
    private static void StartEmbedded()
    {
        if (!PreviewLink.IsEmbedded(AlphaSession.Current)) return;
        embedded = true;
        Hide();
        var preview = new GameObject("Embedded preview");
        DontDestroyOnLoad(preview);
        preview.AddComponent<EmbeddedPreview>();
    }

    private static void Hide()
    {
        var window = Window();
        if (window == IntPtr.Zero) return;
        SendDouble(window, Selector("setAlphaValue:"), 0d);
        SendBool(window, Selector("setIgnoresMouseEvents:"), true);
    }

    private sealed class EmbeddedPreview : MonoBehaviour
    {
        // Widths and heights of the surfaces are multiples of this, so that dragging a divider rarely needs new ones.
        private const int Step = 256;
        private const int WithoutEditor = 100;

        private static EmbeddedPreview current;
        private static Commit commit, commitOriginal;
        private static RenderEvent captured;
        private readonly Surface[] surfaces = new Surface[PreviewLink.Slots];
        private readonly BlockingCollection<PreviewLink.Frame> drawn = new();
        private PreviewLink link;
        private uint ticks, editor;
        private IntPtr device, finished;
        private long number, frameStarted;
        private int buttons;

        private struct Surface { public IntPtr Memory, Texture; public ulong Format; public int Width, Height; public long Id; }
        private delegate void Commit(IntPtr buffer, IntPtr selector);
        private delegate void RenderEvent(int id);
        private RenderTexture capture;
        private IntPtr captureTexture;
        // From the main thread to the render thread, one for each render event.
        private readonly ConcurrentQueue<(IntPtr Texture, long Started)> captures = new();
        // Counts the events since the last commit, and belongs to the render thread.
        [ThreadStatic] private static int capturesReady;

        private void Awake()
        {
            current = this;
            link = new PreviewLink(AlphaSession.Current);
            link.Reset();
            // Unique among all the Views that this Edit will have.
            number = PreviewLink.Now;
            ticks = PreviewLink.NewPort();
            FollowCommands();
            WaitForEditorFirst();
            new Thread(PublishFinished) { IsBackground = true, Priority = System.Threading.ThreadPriority.Highest }.Start();
        }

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
                try { if (current.captures.TryDequeue(out var next)) current.Copy(buffer, next.Texture, next.Started); }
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
                }
                ScreenCapture.CaptureScreenshotIntoRenderTexture(capture);
                captures.Enqueue((captureTexture, frameStarted));
                GL.IssuePluginEvent(notify, 0);
            }
        }

        private void Copy(IntPtr buffer, IntPtr texture, long started)
        {
            var width = (int)SendCount(texture, Selector("width"));
            var height = (int)SendCount(texture, Selector("height"));
            var format = SendCount(texture, Selector("pixelFormat"));
            var slot = FreeSlot();
            if (slot < 0) { link.Dropped++; return; }
            ref var surface = ref surfaces[slot];
            if (surface.Width < width || surface.Height < height || surface.Width >= width + 2 * Step || surface.Height >= height + 2 * Step ||
                surface.Format != format)
            {
                Release(surface);
                surface = default;
                if (!TryCreate(slot, (width + Step - 1) / Step * Step, (height + Step - 1) / Step * Step, format, out surface)) return;
            }
            var frame = new PreviewLink.Frame { Number = ++number, Slot = slot, Surface = surface.Id, Width = width, Height = height,
                Started = started };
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
            foreach (var slot in Enumerable.Range(0, surfaces.Length).OrderBy(slot => lastUsed[slot]))
            {
                if (newest != 0 && (newest & 0xFF) == slot || Volatile.Read(ref pending[slot]) != 0) continue;
                link.Withdraw(slot);
                if (surfaces[slot].Memory != IntPtr.Zero && PreviewLink.InUse(surfaces[slot].Memory)) continue;
                lastUsed[slot] = number;
                pending[slot] = 1;
                return slot;
            }
            return -1;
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
            if (editor != 0 && !greeted) greeted = PreviewLink.SendHello(editor, ticks);
            if (surface.Texture != IntPtr.Zero && greeted && PreviewLink.SendSurface(editor, PreviewLink.PortOf(surface.Memory), frame)) return true;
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
            foreach (var next in drawn.GetConsumingEnumerable())
            {
                var frame = next;
                while (!WaitForEvent(finished, Selector("waitUntilSignaledValue:timeoutMS:"), (ulong)frame.Number, 1000)) { }
                frame.Finished = PreviewLink.Now;
                link.Publish(frame);
                Volatile.Write(ref pending[frame.Slot], 0);
            }
        }

        // Runs before Unity takes the time of the new frame.
        private void WaitForEditorFirst()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            loop.subSystemList = loop.subSystemList.Prepend(new PlayerLoopSystem { type = typeof(EmbeddedPreview), updateDelegate = WaitForEditor }).ToArray();
            PlayerLoop.SetPlayerLoop(loop);
        }

        private void WaitForEditor()
        {
            // An export draws as fast as it can, on its own clock.
            if (!AlphaInstanceBadge.Recording && Time.captureFramerate == 0)
            {
                QualitySettings.vSyncCount = 0;
                UnityEngine.Application.targetFrameRate = -1;
                if (PreviewLink.TryReceive(ticks, WithoutEditor, out _))
                    while (PreviewLink.TryReceive(ticks, 0, out _)) { }
            }
            frameStarted = PreviewLink.Now;
        }

        private void Update()
        {
            var window = Window();
            if (window == IntPtr.Zero) return;
            Resize(window);
            while (link.TryReceive(out var input)) Dispatch(window, input);
        }

        private void Resize(IntPtr window)
        {
            var (width, height) = link.Wanted;
            if (width < 100 || height < 100 || width == Screen.width && height == Screen.height || AlphaInstanceBadge.Recording || Time.captureFramerate != 0) return;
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
            var type = input.Kind switch
            {
                PreviewLink.Pointer.Down => input.Button == 0 ? leftDown : rightDown,
                PreviewLink.Pointer.Up => input.Button == 0 ? leftUp : rightUp,
                _ => (buttons & 1) != 0 ? leftDragged : (buttons & 2) != 0 ? rightDragged : moved
            };
            var content = SendRectForRect(window, Selector("contentRectForFrameRect:"), SendRect(window, Selector("frame")));
            var shared = MouseEvent(objc_getClass("NSEvent"),
                Selector("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
                type, input.X * content.Width, (1 - input.Y) * content.Height, (ulong)input.Modifiers, PreviewLink.Now / 1e9,
                (long)SendCount(window, Selector("windowNumber")), IntPtr.Zero, 0, 1, buttons != 0 ? 1f : 0f);
            SendObject(Application(), Selector("sendEvent:"), shared);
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
