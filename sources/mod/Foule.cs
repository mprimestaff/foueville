using System;
using System.Linq;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.World;

namespace Foueville
{
	// Serveur à beaucoup de joueurs. 3D Terraria ouvre côté serveur un monde par joueur, et recalcule à chaque fois tout le plan du terrain :
	// une à trois secondes d'arrêt pour tout le monde à chaque arrivée. Le plan ne dépend que de la graine : on n'en garde qu'un, partagé.
	public class Foule : ModSystem
	{
		public static bool Active = true;
		public static int Partages;
		private static readonly object _verrou = new();
		private static TerrainGenerator _plan;
		private static (int, bool, bool, bool, bool, bool, bool, bool, bool, int) _cle;
		private static int[] _sortes;
		private delegate void OrigPrendre(TerrainGenerator g, byte[] garde);

		public override void Load()
		{
			if (!Main.dedServ)
				return;
			MonoModHooks.Modify(typeof(VoxelWorld).GetConstructors(Jeu.Tout).First(c => c.GetParameters().Length > 5), il =>
			{
				var c = new ILCursor(il);
				if (c.TryGotoNext(i => i.OpCode == OpCodes.Newobj && i.Operand is Mono.Cecil.MethodReference m && m.DeclaringType.Name == "TerrainGenerator"))
				{
					c.Next.OpCode = OpCodes.Call;
					c.Next.Operand = il.Import(typeof(Foule).GetMethod(nameof(Plan)));
				}
				else
					Foueville.Moi.Logger.Warn("Foule : la création du terrain a changé, chaque joueur aura son plan.");
			});
			foreach (var (nom, lire) in new[] { ("TakeGiants", "GiantsKept"), ("TakeDesert", "DesertKept"), ("TakeWideWays", "WideWaysKept") })
			{
				var garde = Jeu.Methode(typeof(TerrainGenerator), lire).CreateDelegate<Func<TerrainGenerator, byte[]>>();
				Protection.Brancher(typeof(TerrainGenerator), nom, (Action<OrigPrendre, TerrainGenerator, byte[]>)((orig, g, k) =>
				{
					// Déjà réglé pareil par le premier : on n'y retouche pas pendant que d'autres s'en servent.
					if (ReferenceEquals(g, _plan) && Partages > 0 && k != null && garde(g).AsSpan().SequenceEqual(k))
						return;
					orig(g, k);
				}), typeof(byte[]));
			}
		}

		public override void Unload() { _plan = null; Partages = 0; }

		public static TerrainGenerator Plan(int graine, int[] sortes, bool a, bool b, bool c, bool d, bool e, bool f, bool g, bool h, int rivieres)
		{
			lock (_verrou)
			{
				var cle = (graine, a, b, c, d, e, f, g, h, rivieres);
				if (Active && _plan != null && cle.Equals(_cle) && (sortes == _sortes || sortes != null && _sortes != null && sortes.AsSpan().SequenceEqual(_sortes)))
				{
					Partages++;
					return _plan;
				}
				var plan = new TerrainGenerator(graine, sortes, a, b, c, d, e, f, g, h, rivieres);
				(_plan, _cle, _sortes, Partages) = (plan, cle, sortes?.ToArray(), 0);
				return plan;
			}
		}
	}
}
