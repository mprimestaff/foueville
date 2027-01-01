using System;
using System.Collections.Generic;
using System.Reflection;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Microsoft.Xna.Framework;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// 3D Terraria range les images de tous les meubles sur une seule planche de 2048 x 2048, rangée par rangée, avec beaucoup de trous.
	// Une fois pleine, plus aucun nouveau meuble ne pouvait être posé (donc plus d'atelier, et des crafts impossibles).
	// Ici chaque image va dans le trou libre où elle s'ajuste le mieux.
	public class RangePlanche : ModSystem
	{
		private delegate bool OrigRanger(ObjectSheet soi, Color[] image, int l, int h, out int x, out int y);
		private delegate bool Ranger(OrigRanger orig, ObjectSheet soi, Color[] image, int l, int h, out int x, out int y);

		private static readonly FieldInfo Bas = typeof(ObjectSheet).GetField("_rowY", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly FieldInfo Haut = typeof(ObjectSheet).GetField("_rowTall", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly List<Rectangle> _libres = new();
		private static readonly List<Rectangle> _coupes = new();
		private static int _generation = -1, _fond;
		public static long Aire;
		public static int Refus;
		public static readonly Dictionary<(int, int), int> Tailles = new();

		// La planche d'origine (2048) est déjà pleine à l'ouverture d'un monde : plus de sept cents objets (toilettes, pylônes, reliques,
		// boîtes à musique, meubles de cristal...) n'avaient plus de place et ne pouvaient pas être posés du tout. On la passe à 4096.
		public const int Cote = 4096;
		private static readonly FieldInfo _pixels = typeof(ObjectSheet).GetField("_pixels", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly FieldInfo _change = typeof(ObjectSheet).GetField("_changed", BindingFlags.Instance | BindingFlags.NonPublic);

		private static Color[] Pixels(ObjectSheet s)
		{
			if (_pixels.GetValue(s) is not Color[] p || p.Length != Cote * Cote) _pixels.SetValue(s, p = new Color[Cote * Cote]);
			return p;
		}

		private static void Agrandir()
		{
			(Type, string)[] ou =
			{
				(typeof(ObjectItems), "AsStand"), (typeof(TreasureScan), "WriteObjects"), (typeof(ChunkMesher), "Build"), (typeof(ChunkMesher), "AddObject"), (typeof(ChunkMesher), "AddModel"),
				(typeof(ChunkMesher), "AnimatedModelCard"), (typeof(ChunkMesher), "AnimatedFixedCard"), (typeof(ChunkMesher), "AddShown"), (typeof(ChunkMesher), "AddFenceFace"),
				(typeof(GlassLook), "Clear"), (typeof(ObjectLoop), "Make"), (typeof(ObjectLoop), "Show"), (typeof(GraveBody), "Write"), (typeof(ObjectAtlas), "Sync"), (typeof(ObjectAtlas), ".ctor")
			};
			foreach (var (t, nom) in ou)
			{
				int n = 0;
				bool melange = t == typeof(ChunkMesher); // là, seuls les nombres à virgule parlent de la planche
				foreach (MethodBase m in nom == ".ctor" ? (MethodBase[])t.GetConstructors(Jeu.Tout) : t.GetMethods(Jeu.Tout | BindingFlags.DeclaredOnly))
				{
					if (m.Name != nom || m.GetMethodBody() == null) continue;
					MonoModHooks.Modify(m, il =>
					{
						foreach (Instruction i in il.Instrs)
						{
							if (i.OpCode == OpCodes.Ldc_R4 && (float)i.Operand == 1f / 2048f) { i.Operand = 1f / Cote; n++; }
							else if (!melange && i.OpCode == OpCodes.Ldc_I4 && (int)i.Operand == 2048) { i.Operand = Cote; n++; }
						}
					});
				}
				if (n == 0) Foueville.Moi.Logger.Warn($"Planche : rien à agrandir dans {t.Name}.{nom}");
			}
			Protection.Brancher(typeof(ObjectSheet), "MarkAllChanged", (Action<Action<ObjectSheet>, ObjectSheet>)((orig, soi) =>
			{
				var l = (List<Rectangle>)_change.GetValue(soi);
				l.Clear();
				int bas = Math.Min(Cote, (int)Bas.GetValue(soi) + (int)Haut.GetValue(soi) + 1);
				if (soi.Pictures > 0) for (int y = 0; y < bas; y += 256) l.Add(new Rectangle(0, y, Cote, Math.Min(256, bas - y)));
			}));
			Protection.Brancher(typeof(ObjectSheet), "Reset", (Action<Action<ObjectSheet>, ObjectSheet>)((orig, soi) =>
			{
				orig(soi);
				if (_pixels.GetValue(soi) is Color[] p) Array.Clear(p);
			}));
			// HD Reshade garde de cette planche une copie deux fois plus fine : quatre fois la mémoire, pour des meubles déjà nets. On s'en passe.
			try
			{
				if (!Terraria.Main.dedServ && ModLoader.TryGetMod("Terraria3DHDReshade", out Mod hd) && hd.Code.GetType("Terraria3DHDReshade.VoxelTextures3D")?.GetMethod("FollowObjects", Jeu.Tout) is MethodInfo suivre)
					MonoModHooks.Add(suivre, (Action<Action<object, object>, object, object>)((orig, soi, o) => { }));
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Planche HD : " + e.Message); }
		}

		public override void Load()
		{
			Agrandir();
			Protection.Brancher(typeof(ObjectSheet), "TryAdd", (Ranger)Placer, typeof(Color[]), typeof(int), typeof(int), typeof(int).MakeByRefType(), typeof(int).MakeByRefType());
			Protection.Brancher(typeof(ObjectLoop), "Make", (Tourner)((orig, k, t, a, b) => { SansPartage = true; try { return orig(k, t, a, b); } finally { SansPartage = false; } }), typeof(ObjectKind), typeof(int), typeof(Func<int, int, int, int>), typeof(Func<int, long>));
		}

		private delegate bool OrigTourner(ObjectKind k, int t, Func<int, int, int, int> a, Func<int, long> b);
		private delegate bool Tourner(OrigTourner orig, ObjectKind k, int t, Func<int, int, int, int> a, Func<int, long> b);

		public override void Unload() { _libres.Clear(); _generation = -1; }

		private static bool Placer(OrigRanger orig, ObjectSheet soi, Color[] image, int l, int h, out int x, out int y)
		{
			x = y = 0;
			if (image == null || l < 1 || h < 1 || image.Length < l * h || l > Cote - 2 || h > Cote - 2)
				return false;
			lock (_libres)
			{
				if (_generation != soi.Generation)
				{
					(_generation, _fond, Aire, Refus) = (soi.Generation, (int)Bas.GetValue(soi) + (int)Haut.GetValue(soi) + 1, 0, 0);
					Tailles.Clear();
					_libres.Clear();
					_connues.Clear();
					_parts.Clear();
					if (_fond <= 2) _fond = 1;
					_libres.Add(new Rectangle(1, _fond, Cote - 1, Cote - _fond));
				}
				// Deux fois la même image (animations, variantes) : une seule place. Sauf pour les copies que le jeu repeint à chaque image.
				ulong cle = 0;
				if (!SansPartage)
				{
					cle = Cle(image, l, h);
					if (_connues.TryGetValue(cle, out Rectangle deja) && deja.Width == l && deja.Height == h && Pareille(Pixels(soi), deja, image))
					{
						_parts[(deja.X, deja.Y)] = _parts.GetValueOrDefault((deja.X, deja.Y), 1) + 1;
						(x, y) = (deja.X, deja.Y);
						Partages++;
						return true;
					}
				}
				int lg = l + 1, hg = h + 1, choix = -1, court = int.MaxValue, long_ = int.MaxValue; // un pixel vide entre deux images
				for (int i = 0; i < _libres.Count; i++)
				{
					Rectangle r = _libres[i];
					if (r.Width < lg || r.Height < hg) continue;
					int a = Math.Min(r.Width - lg, r.Height - hg), b = Math.Max(r.Width - lg, r.Height - hg);
					if (a < court || a == court && b < long_) (choix, court, long_) = (i, a, b);
				}
				Aire += lg * hg;
				Tailles[(l, h)] = Tailles.GetValueOrDefault((l, h)) + 1;
				if (choix < 0) { Refus++; return false; }
				var pris = new Rectangle(_libres[choix].X, _libres[choix].Y, lg, hg);
				Couper(pris);
				(x, y) = (pris.X, pris.Y);
				Color[] planche = Pixels(soi);
				for (int i = 0; i < h; i++)
					Array.Copy(image, i * l, planche, x + (y + i) * Cote, l);
				if (!SansPartage) _connues[cle] = new Rectangle(x, y, l, h);
				_fond = Math.Max(_fond, y + h);
				Bas.SetValue(soi, _fond);
				Haut.SetValue(soi, 0);
				Toucher.Invoke(soi, new object[] { new Rectangle(x, y, l, h) });
				Compter.Invoke(soi, new object[] { soi.Pictures + 1 });
				return true;
			}
		}

		public static bool SansPartage;
		public static int Partages, Rendues;
		private static readonly Dictionary<ulong, Rectangle> _connues = new();
		private static readonly Dictionary<(int, int), int> _parts = new();

		private static ulong Cle(Color[] c, int l, int h)
		{
			ulong k = 1469598103934665603UL ^ (ulong)(l * 4099 + h);
			for (int i = 0; i < l * h; i++) k = (k ^ c[i].PackedValue) * 1099511628211UL;
			return k;
		}

		private static bool Pareille(Color[] planche, Rectangle r, Color[] image)
		{
			for (int j = 0; j < r.Height; j++)
				if (!planche.AsSpan(r.X + (r.Y + j) * Cote, r.Width).SequenceEqual(image.AsSpan(j * r.Width, r.Width))) return false;
			return true;
		}

		// Rend la place d'une image dont plus rien ne se sert.
		public static void Rendre(int x, int y, int l, int h)
		{
			if (l < 1 || h < 1 || _generation != ObjectSheet.Shared.Generation) return;
			lock (_libres)
			{
				if (_parts.TryGetValue((x, y), out int n) && n > 1) { _parts[(x, y)] = n - 1; return; }
				_parts.Remove((x, y));
				foreach (var c in _connues) if (c.Value.X == x && c.Value.Y == y) { _connues.Remove(c.Key); break; }
				_libres.Add(new Rectangle(x, y, l + 1, h + 1));
				Rendues++;
			}
		}

		private static readonly MethodInfo Toucher = typeof(ObjectSheet).GetMethod("Touch", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly MethodInfo Compter = typeof(ObjectSheet).GetProperty("Pictures").GetSetMethod(true);

		// Retire « pris » de tous les trous libres, puis jette les trous contenus dans un autre.
		private static void Couper(Rectangle pris)
		{
			_coupes.Clear();
			for (int i = _libres.Count - 1; i >= 0; i--)
			{
				Rectangle r = _libres[i];
				if (!r.Intersects(pris)) continue;
				_libres[i] = _libres[^1];
				_libres.RemoveAt(_libres.Count - 1);
				if (pris.X > r.X) _coupes.Add(new Rectangle(r.X, r.Y, pris.X - r.X, r.Height));
				if (pris.Right < r.Right) _coupes.Add(new Rectangle(pris.Right, r.Y, r.Right - pris.Right, r.Height));
				if (pris.Y > r.Y) _coupes.Add(new Rectangle(r.X, r.Y, r.Width, pris.Y - r.Y));
				if (pris.Bottom < r.Bottom) _coupes.Add(new Rectangle(r.X, pris.Bottom, r.Width, r.Bottom - pris.Bottom));
			}
			for (int i = 0; i < _coupes.Count; i++)
			{
				bool dedans = false;
				for (int k = 0; k < _coupes.Count && !dedans; k++)
					dedans = k != i && _coupes[k].Contains(_coupes[i]) && (_coupes[k] != _coupes[i] || k < i);
				for (int k = 0; k < _libres.Count && !dedans; k++)
					dedans = _libres[k].Contains(_coupes[i]);
				if (!dedans) _libres.Add(_coupes[i]);
			}
		}
	}
}
