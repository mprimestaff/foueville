using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Net;
using TerraVoxel.Net.Game;
using TerraVoxel.Physics;

namespace Foueville
{
	// Tout ce qui touche à 3D Terraria passe par ici : si une mise à jour casse quelque chose, c'est ici qu'on répare.
	public static class Jeu
	{
		public const BindingFlags Tout = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
		public static readonly Color Or = new(255, 217, 94), Vert = new(143, 240, 164), Rouge = new(255, 150, 140);

		public static VoxelGame G => VoxelSystem.Active ? VoxelSystem.Game : null;
		public static bool Pret => G?.World != null && G.Player != null;
		public static Vector3 Pos => G.Player.Position;
		public static bool BossPresent => Pret && G.Mobs != null && G.Mobs.BossAbout != 0;

		public static (int x, int y, int z) Bloc(Vector3 p) => ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));

		public static MethodInfo Methode(Type t, string nom, params Type[] args) =>
			t.GetMethod(nom, Tout, null, args, null) ?? throw new Exception($"3D Terraria a changé : {t.Name}.{nom} est introuvable. Le mod Foueville doit être mis à jour.");

		public static object Lire(object o, string champ) => o.GetType().GetField(champ, Tout)?.GetValue(o);

		public static void Aller(Vector3 p)
		{
			var (x, y, z) = Bloc(p + new Vector3(0, 0.1f, 0));
			Methode(typeof(VoxelGame), "TeleportDeep", typeof(int), typeof(int), typeof(int), typeof(bool)).Invoke(G, new object[] { x, y, z, false });
		}

		public static void AllerAuSpawn()
		{
			if (Etat.Fonde)
				Aller(new Vector3(Etat.X + 0.5f, Etat.Sol + 1, Etat.Z - Fontaine.Recul + 0.5f));
			else
			{
				Methode(typeof(VoxelGame), "PlaceAtSpawn").Invoke(G, null);
				G.Player.Velocity = Vector3.Zero;
				G.Player.ResetFall();
			}
		}

		public static (int x, int z) SpawnDuMonde() => ((int)Lire(G, "_spawnX"), (int)Lire(G, "_spawnZ"));

		public static Vector3? PosDe(int joueur)
		{
			if (joueur == Main.myPlayer)
				return Pos;
			if (NetGlue.Client?.Others != null && NetGlue.Client.Others.TryGetValue(joueur, out NetPlayerState s))
				return new Vector3(s.X, s.Y, s.Z);
			return null;
		}

		public static void Dire(string t, Color? c = null)
		{
			if (!Main.dedServ)
				Main.NewText(t, c ?? Color.White);
			Banc.Noter("chat: " + t);
		}
	}
}
