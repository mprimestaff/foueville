using System;
using Terraria.ModLoader;
using TerraVoxel.World;

namespace Foueville
{
	// Grottes lisses : 3D Terraria grignote les parois au hasard, bloc par bloc. On garde le même tracé, sans ce hasard.
	public class Grottes : ModSystem
	{
		public static bool Lisses = true;
		private delegate bool OrigOuvert(TerrainGenerator g, float v, int x, int y, int z, int profondeur);

		public override void Load() => Protection.Brancher(typeof(TerrainGenerator), "OpenAt",
			(Func<OrigOuvert, TerrainGenerator, float, int, int, int, int, bool>)((orig, g, v, x, y, z, p) => Lisses ? v > 0f : orig(g, v, x, y, z, p)), typeof(float), typeof(int), typeof(int), typeof(int), typeof(int));
	}
}
