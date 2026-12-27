using System.IO.Pipes;

namespace MajdataCollaboration;

/// <summary>Accepts the clients of a named pipe one after another.</summary>
public sealed class PipeListener
{
    private readonly string name;
    private NamedPipeServerStream? waiting;

    public PipeListener(string name) => this.name = name;

    // All pipe objects of one name share a listening socket on macOS. It closes with the last of them and
    // drops every client that is already in its queue, so the next object has to exist before the caller
    // can dispose this one.
    public async Task<NamedPipeServerStream> Accept(CancellationToken token)
    {
        var pipe = waiting ?? Create();
        waiting = null;
        var accepted = false;
        try
        {
            await pipe.WaitForConnectionAsync(token);
            accepted = true;
            return pipe;
        }
        finally
        {
            if (!token.IsCancellationRequested) waiting = Create();
            if (!accepted) pipe.Dispose();
        }
    }

    private NamedPipeServerStream Create() => new(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
}
