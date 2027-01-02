using System;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.World;

namespace Foueville
{
	// Ctrl maintenu : la pioche casse 8 blocs d'un coup, un cube de 2 x 2 x 2.
	public class Terrassier : ModSystem
	{
		private delegate void OrigCasser(VoxelGame g, Player j, int x, int y, int z, byte bloc, bool discret);
		private static bool _dedans;
		private static readonly MethodInfo _pioche = typeof(VoxelGame).GetMethod("PickNeededAt", Jeu.Tout);
		public static bool Force; // banc d'essai

		public static bool Tenu => Force || (Main.keyState.IsKeyDown(Keys.LeftControl) || Main.keyState.IsKeyDown(Keys.RightControl)) && !Main.drawingPlayerChat;

		public override void Load()
		{
			if (Main.dedServ) return;
			Protection.Brancher(typeof(VoxelGame), "BreakBlock", (Action<OrigCasser, VoxelGame, Player, int, int, int, byte, bool>)Casser, typeof(Player), typeof(int), typeof(int), typeof(int), typeof(byte), typeof(bool));
		}

		// Dans Terraria, Ctrl allume aussi le curseur malin : il gênerait la visée.
		public override void PostUpdateInput()
		{
			if (Main.dedServ || !Tenu || !Jeu.Pret) return;
			PlayerInput.Triggers.Current.SmartCursor = false;
			Main.SmartCursorWanted_Mouse = false;
		}

		private static void Casser(OrigCasser orig, VoxelGame g, Player j, int x, int y, int z, byte bloc, bool discret)
		{
			if (j == Main.LocalPlayer) { HumeurJoueur.Creuses++; Missions.Compter(Missions.Geste.Creuser); }
			Item outil = j?.HeldItem;
			bool large = !_dedans && !discret && Tenu && j == Main.LocalPlayer && outil != null && !outil.IsAir && outil.pick > 0 && !Blocks.Trunk[bloc];
			int nx = 0, ny = 0, nz = 0;
			Vector3 ou = default;
			if (large)
			{
				object vise = Jeu.Lire(g, "_target");
				nx = Convert.ToInt32(Champ(vise, "NormalX")); ny = Convert.ToInt32(Champ(vise, "NormalY")); nz = Convert.ToInt32(Champ(vise, "NormalZ"));
				ou = g.Player.EyePosition + g.Player.LookDirection * Convert.ToSingle(Champ(vise, "Distance"));
			}
			orig(g, j, x, y, z, bloc, discret);
			if (!large) return;
			_dedans = true;
			try
			{
				VoxelWorld w = g.World;
				// Le cube part du bloc visé, s'étend du côté du bloc où tombe le regard et s'enfonce derrière la face.
				var (sx, sy, sz) = (nx != 0 ? -nx : ou.X - x >= 0.5f ? 1 : -1, ny != 0 ? -ny : ou.Y - y >= 0.5f ? 1 : -1, nz != 0 ? -nz : ou.Z - z >= 0.5f ? 1 : -1);
				for (int n = 1; n < 8; n++)
					{
						int bx = x + (n & 1) * sx, by = y + (n >> 1 & 1) * sy, bz = z + (n >> 2 & 1) * sz;
						byte q = w.GetBlock(bx, by, bz);
						if (q == 0 || !Blocks.Solid[q] || Blocks.Trunk[q] || w.HoldsUpChest(bx, by, bz)) continue;
						if (Blocks.Trunk[w.GetBlock(bx, by + 1, bz)]) continue; // ne déracine pas les arbres
						if (!Admin.Batir && (Etat.Protege(bx, by, bz) || !Factions.PeutConstruire(Identite.Moi, bx, bz))) continue;
						if (!BlockItems.CanBreak(q, outil, Convert.ToInt32(_pioche.Invoke(_pioche.IsStatic ? null : g, new object[] { q, bx, by, bz })))) continue;
						orig(g, j, bx, by, bz, q, true);
					}
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Creuser à 8 : " + (e.InnerException ?? e)); }
			finally { _dedans = false; }
		}

		private static object Champ(object o, string nom) => o.GetType().GetField(nom, Jeu.Tout)?.GetValue(o) ?? o.GetType().GetProperty(nom, Jeu.Tout)?.GetValue(o);
	}
}
