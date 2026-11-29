using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Entities;
using DisCatSharp.Enums;

public class NdiCommands : ApplicationCommandsModule
{
    [SlashCommand("ndi_start", "Join your voice channel and publish each speaker as an NDI audio source")]
    public async Task NdiStart(InteractionContext ctx)
    {
        // Acknowledge first: joining a voice channel can take longer than 3 seconds.
        await ctx.CreateResponseAsync(InteractionResponseType.DeferredChannelMessageWithSource,
            new DiscordInteractionResponseBuilder());

        var voiceChannel = ctx.Member?.VoiceState?.Channel;
        if (voiceChannel is null)
        {
            await ctx.EditResponseAsync(new DiscordWebhookBuilder
            {
                Content = "Join a voice channel first, then run /ndi_start again."
            });
            return;
        }

        try
        {
            await Bridge.StartAsync(voiceChannel);
            await ctx.EditResponseAsync(new DiscordWebhookBuilder
            {
                Content = $"Connected to **{voiceChannel.Name}**. Each person gets an NDI source the first time they speak."
            });
        }
        catch (Exception ex)
        {
            Bridge.Log(ex.ToString());
            await ctx.EditResponseAsync(new DiscordWebhookBuilder
            {
                Content = $"Could not join: {ex.Message}"
            });
        }
    }

    [SlashCommand("ndi_stop", "Leave the voice channel and remove the NDI sources")]
    public async Task NdiStop(InteractionContext ctx)
    {
        var wasRunning = Bridge.IsRunning;
        Bridge.Stop();
        await ctx.CreateResponseAsync(InteractionResponseType.ChannelMessageWithSource,
            new DiscordInteractionResponseBuilder
            {
                Content = wasRunning ? "Disconnected and removed the NDI sources." : "Not connected."
            });
    }
}
