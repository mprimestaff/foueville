using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Rendering;

namespace Foueville
{
	// Objets au sol à la taille de ceux de Minecraft : 3D Terraria les pose grandeur nature, une épée y fait trois blocs.
	public class AuSol : ModSystem
	{
		private const float Part = 0.4f, Grand = 0.62f;
		private delegate bool OrigPoser(SolidItemRenderer r, int objet, Vector3 pied, float taille, int pixels, float age, Vector3 jour, float cache, bool luit);

		public override void Load()
		{
			if (Main.dedServ)
				return;
			Protection.Brancher(typeof(SolidItemRenderer), "Drop", (Func<OrigPoser, SolidItemRenderer, int, Vector3, float, int, float, Vector3, float, bool, bool>)((orig, r, o, p, t, px, a, j, c, l) => orig(r, o, p, Math.Min(t, Grand), px, a, j, c, l)),
				typeof(int), typeof(Vector3), typeof(float), typeof(int), typeof(float), typeof(Vector3), typeof(float), typeof(bool));
			_part = typeof(DroppedItemRenderer).GetField("Share", Jeu.Tout);
		}

		private static System.Reflection.FieldInfo _part;

		// Le réglage du mod (entier, trois quarts, moitié) continue de compter, mais à partir de notre taille.
		public override void PostUpdateEverything()
		{
			if (Main.dedServ || _part == null)
				return;
			float veut = Part * (ModContent.GetInstance<VoxelConfig>().ItemDropSize switch { DropSize.ThreeQuarters => 0.75f, DropSize.Half => 0.5f, _ => 1f });
			if ((float)_part.GetValue(null) != veut)
				_part.SetValue(null, veut);
		}
	}
}
