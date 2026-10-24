using customskin.Common.Networking;
using Microsoft.Xna.Framework;
using Terraria.Localization;
using Terraria.ModLoader;

namespace customskin.Content.Commands
{
	[Autoload(Side = ModSide.Client)]
	public sealed class SkinReloadCommand : ModCommand
	{
		public override CommandType Type => CommandType.Chat;
		public override string Command => "cskinreload";
		public override string Usage => "/cskinreload";
		public override string Description => Language.GetTextValue("Mods.customskin.Commands.Description");

		public override void Action(CommandCaller caller, string input, string[] args)
		{
			if (args.Length == 0)
			{
				ModContent.GetInstance<SkinNetworkSystem>().RequestManualReload();
				return;
			}
			caller.Reply(Language.GetTextValue("Mods.customskin.Commands.Usage"), Color.Orange);
		}
	}
}
