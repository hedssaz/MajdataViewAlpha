using MajdataCollaboration;
using MajdataCore;

namespace MajdataLauncher;

internal sealed partial class JoinRoomWindow
{
    private int listing;

    private void ListEditors(ComboBox targets, List<AlphaSession> sessions)
    {
        var current = ++listing;
        foreach (var session in sessions.Where(item => AlphaSession.IsProcess(item.EditPid, item.EditStart)))
        {
            targets.Items.Add(new Target(session.EditPid, session.EditStart, session.Label + " · PID " + session.EditPid));
            _ = AddTitle(session);
        }

        // macOS does not tell one program the window titles of another, so the editor is asked.
        async Task AddTitle(AlphaSession session)
        {
            var reply = await GroupControl.Send(new(session.Id, session.EditPid, session.EditStart), new GroupCommand());
            if (current != listing || string.IsNullOrWhiteSpace(reply.Title)) return;
            var index = targets.Items.ToList().FindIndex(item => item is Target target && target.Pid == session.EditPid);
            if (index < 0) return;
            var selected = targets.SelectedIndex;
            targets.Items[index] = new Target(session.EditPid, session.EditStart, session.Label + " · " + reply.Title + " · PID " + session.EditPid);
            targets.SelectedIndex = selected;
        }
    }
}
