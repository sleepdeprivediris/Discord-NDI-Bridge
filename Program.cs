// Discord NDI Bridge - desktop app.
// Optional environment variables:
//   DISCORD_GUILD_ID          register /ndi_start and /ndi_stop on this server only (default: global)
//   PCM_RATE / PCM_CHANNELS   incoming PCM format override (default 48000 Hz, 1 channel)

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.ToString(), "Unexpected error", MessageBoxButtons.OK, MessageBoxIcon.Error);

        if (int.TryParse(Environment.GetEnvironmentVariable("PCM_RATE"), out var rate)) Bridge.SampleRate = rate;
        if (int.TryParse(Environment.GetEnvironmentVariable("PCM_CHANNELS"), out var ch)) Bridge.Channels = ch;

        try
        {
            // Initialise NDI on a background (non-UI) thread, so the NDI library does not
            // attach itself to the window's message loop.
            Task.Run(Ndi.Init).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Could not load the NDI runtime. Install NDI Tools / the NDI Runtime and try again.\n\n" + ex.Message,
                "NDI not available", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Application.Run(new MainForm());
        Ndi.Shutdown();
    }
}
