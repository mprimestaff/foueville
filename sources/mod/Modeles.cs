using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Nos modèles à la place de ceux de 3D Terraria. Ce sont des fichiers Blockbench : ceux du mod, remplacés
	// par ceux du dossier Foueville/modeles s'il existe (c'est là que le launcher déposera ceux du GitHub).
	public class Modeles : ModSystem
	{
		private delegate HeldMesh OrigObjet(int objet, Color[] pixels, int large, int haut);
		private delegate Matrix OrigPrise(int objet, HeldHold tenue, in HeldMotion m);
		private delegate Matrix HookPrise(OrigPrise orig, int objet, HeldHold tenue, in HeldMotion m);
		private delegate bool OrigMob(int npc, out ModelTable.Entry e);

		private static readonly Dictionary<int, BoxModel> Objets = new();
		private static readonly Dictionary<int, ModelTable.Entry> Mobs = new();

		public override void Load()
		{
			if (File.Exists(Path.Combine(Main.SavePath, "Foueville", "anciens-modeles.txt")))
				return;
			foreach (string brut in Encoding.UTF8.GetString(Lire("modeles.txt")).Split('\n'))
			{
				string l = brut.Trim();
				int egal = l.IndexOf('=');
				if (egal <= 0 || l[0] == '#')
					continue;
				string nom = l[..egal].Trim();
				string[] a = l[(egal + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
				try { Poser(nom, a); }
				catch (Exception e) { Mod.Logger.Warn($"Modèle {nom} ignoré : {e.Message}"); }
			}
			if (Main.dedServ)
				return;
			LireObjets();
			// Son image est en diagonale, donc le jeu le tenait comme un bâton, canon en l'air. C'est une arme : on la pointe devant soi.
			Protection.Brancher(typeof(HeldItemPose), "HoldFor", (HookTenue)((OrigTenue orig, in HeldItemFacts o) => o.Type == ItemID.PortalGun ? HeldHold.Aimed : orig(in o)), typeof(HeldItemFacts).MakeByRefType());
			Protection.Brancher(typeof(ItemSculpt), "Crossbow", Objet, typeof(int), typeof(Color[]), typeof(int), typeof(int));
			// À la première personne, la toile entière cacherait la vue : on la réduit autour de la main.
			Protection.Brancher(typeof(HeldItemPose), "ForItem", (HookPrise)((OrigPrise orig, int o, HeldHold tenue, in HeldMotion m) =>
			{
				Matrix p = orig(o, tenue, in m);
				if (o >= ItemID.Count && ItemLoader.GetItem(o) is Sceau) return Matrix.CreateScale(0.5f) * p; // un sceau tient dans la main
				if (o is not (ItemID.Umbrella or ItemID.TragicUmbrella)) return p;
				Vector3 main = new(0f, -27f * HeldItemPose.PixelSize(54), 0f);
				return Matrix.CreateTranslation(-main) * Matrix.CreateScale(0.6f) * Matrix.CreateTranslation(main) * p;
			}), typeof(int), typeof(HeldHold), typeof(HeldMotion).MakeByRefType());
			var slime = new Slime();
			ModelTable.TryGet(NPCID.BlueSlime, out ModelTable.Entry vieux);
			Mobs[NPCID.BlueSlime] = new ModelTable.Entry { Npc = NPCID.BlueSlime, Name = "Slime", Family = vieux?.Family ?? "crawlers", Frames = 2, Plan = slime };
			Gestes.Brancher();
			Protection.Brancher(typeof(PlayerBody), "Get", Corps, typeof(Player), typeof(float), typeof(bool), typeof(bool), typeof(bool));
			Protection.Brancher(typeof(ModelTable), "TryGet", Mob, typeof(int), typeof(ModelTable.Entry).MakeByRefType());
		}

		// 3D Terraria sait donner un vrai volume à tous les objets, mais ne le fait pas par défaut.
		public override void PostSetupContent()
		{
			Nettoyer();
			Calmer();
			if (!Main.dedServ && Mobs.Count > 0 && Reglages.Moi.TexturesOutils)
				Habiller();
			if (!Main.dedServ && Mobs.Count > 0 && Reglages.Moi.ObjetsEn3D)
				EnVolume(true);
		}

		// Le réglage se remet à zéro quand le jeu relit ses options : on le retient tant que le joueur veut des objets en 3D.
		public static bool Verrou3D = true;
		public override void PostUpdateEverything()
		{
			if (!Main.dedServ && Main.GameUpdateCount % 60 == 0)
				CalmerImage();
			if (!Main.dedServ && Verrou3D && Mobs.Count > 0)
			{
				VoxelConfig c = ModContent.GetInstance<VoxelConfig>();
				if (c != null && c.Items3D != Reglages.Moi.ObjetsEn3D)
					c.Items3D = Reglages.Moi.ObjetsEn3D;
			}
		}

		private delegate Color[] OrigDouble(Color[] de, int pas, Rectangle part, Rectangle bords, float force, bool entier, bool face, bool use);

		// HD Reshade repeint chaque bloc avec un grain au hasard. On repart des vraies images de Terraria et on ne garde qu'un peu de ce grain.
		private static void Calmer()
		{
			if (Main.dedServ || !ModLoader.TryGetMod("Terraria3DHDReshade", out Mod hd))
				return;
			try
			{
				Type t = hd.Code.GetType("Terraria3DHDReshade.PixelPainter");
				MonoModHooks.Modify(t.GetMethod("Face", Jeu.Tout), il =>
				{
					var c = new MonoMod.Cil.ILCursor(il);
					MonoMod.Cil.ILLabel suite = c.DefineLabel();
					c.EmitDelegate<Func<bool>>(() => Reglages.Moi.Grain < 60);
					c.Emit(Mono.Cecil.Cil.OpCodes.Brfalse, suite);
					c.Emit(Mono.Cecil.Cil.OpCodes.Ldnull);
					c.Emit(Mono.Cecil.Cil.OpCodes.Ret);
					c.MarkLabel(suite);
				});
				MonoModHooks.Add(t.GetMethod("Double", Jeu.Tout), (OrigDouble orig, Color[] de, int pas, Rectangle part, Rectangle bords, float force, bool entier, bool face, bool use) =>
					orig(de, pas, part, bords, force * Reglages.Moi.Grain / 100f, entier, face, use && Reglages.Moi.Grain >= 60));
				object conf = hd.Code.GetType("Terraria3DHDReshade.GraphicsConfig") is { } gc ? typeof(ModContent).GetMethod("GetInstance").MakeGenericMethod(gc).Invoke(null, null) : null;
				_reglagesHD = conf;
				TexturesCalmes();
				Foueville.Moi.Logger.Info("Textures calmes : grain à " + Reglages.Moi.Grain + " %");
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Textures calmes : " + e.Message); }
		}

		private static object _reglagesHD;

		// « Detailed Textures » de HD Reshade est éteint par défaut. On ne le fait qu'une fois : qui le rallume ensuite le garde.
		private static void TexturesCalmes()
		{
			try
			{
				string fait = System.IO.Path.Combine(Main.SavePath, "Foueville", "textures-hd.txt");
				if (_reglagesHD is not Terraria.ModLoader.Config.ModConfig c || System.IO.File.Exists(fait) || c.GetType().GetField("DetailedTextures") is not { } d) return;
				if (d.GetValue(c) is true) { d.SetValue(c, false); c.SaveChanges(); }
				System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fait));
				System.IO.File.WriteAllText(fait, "Detailed Textures éteint par défaut par Foueville.");
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Textures HD : " + e.Message); }
		}

		// Le grain de film et le relief accentuent le bruit à l'image : on les baisse aussi, sans toucher au fichier de réglages du joueur.
		private static void CalmerImage()
		{
			if (_reglagesHD == null || Reglages.Moi.Grain >= 60)
				return;
			Type t = _reglagesHD.GetType();
			t.GetField("FilmGrain")?.SetValue(_reglagesHD, 0f);
			FieldInfo r = t.GetField("Relief");
			if (r != null && (float)r.GetValue(_reglagesHD) > 0.5f)
				r.SetValue(_reglagesHD, 0.5f);
		}

		private delegate void OrigDetail(object soi, object rendu, object maille);

		// HD Reshade rajoute du grain sur chaque pixel des objets tenus. On les veut nets ; les blocs, eux, gardent leur détail.
		private void Nettoyer()
		{
			if (Main.dedServ || !ModLoader.TryGetMod("Terraria3DHDReshade", out Mod hd))
				return;
			MethodInfo d = hd.Code.GetType("Terraria3DHDReshade.VoxelTextures3D")?.GetMethod("DetailItem", Jeu.Tout);
			if (d == null)
			{
				Mod.Logger.Warn("HD Reshade a changé : les objets gardent son grain.");
				return;
			}
			MonoModHooks.Add(d, (OrigDetail orig, object soi, object rendu, object maille) =>
			{
				if (maille is HeldMesh h && h.Grip != Vector2.Zero && Reglages.Moi.ObjetsNets)
					return;
				orig(soi, rendu, maille);
			});
			Mod.Logger.Info("Objets nets : grain de HD Reshade coupé");
		}

		private static readonly Dictionary<int, ReLogic.Content.Asset<Texture2D>> Origines = new();

		// Nos textures d'outils remplacent celles du jeu partout : en main, dans l'inventaire et par terre.
		// Une image du même nom dans le dossier Foueville/textures passe avant celle du mod.
		private void Habiller()
		{
			var noms = new HashSet<string>(Mod.GetFileNames().Where(f => f.StartsWith("Modeles/textures/")).Select(Path.GetFileNameWithoutExtension));
			string dehors = Path.Combine(Main.SavePath, "Foueville", "textures");
			if (Directory.Exists(dehors))
				noms.UnionWith(Directory.GetFiles(dehors, "*.png").Select(Path.GetFileNameWithoutExtension));
			foreach (string nom in noms)
				try
				{
					if (!ItemID.Search.TryGetId(nom, out int id))
						continue;
					string f = Path.Combine(dehors, nom + ".png");
					ReLogic.Content.Asset<Texture2D> t;
					if (File.Exists(f))
					{
						using var s = new MemoryStream(File.ReadAllBytes(f));
						t = Mod.Assets.CreateUntracked<Texture2D>(s, nom + ".png");
					}
					else
						t = Mod.Assets.Request<Texture2D>("Modeles/textures/" + nom, ReLogic.Content.AssetRequestMode.ImmediateLoad);
					Origines[id] = Terraria.GameContent.TextureAssets.Item[id];
					Terraria.GameContent.TextureAssets.Item[id] = t;
				}
				catch (Exception e) { Mod.Logger.Warn($"Texture {nom} ignorée : {e.Message}"); }
			Mod.Logger.Info($"{Origines.Count} textures d'objets posées");
		}

		public static void EnVolume(bool oui) => ModContent.GetInstance<VoxelConfig>().Items3D = oui;

		private delegate PlayerBody.Pose OrigCorps(PlayerBody soi, Player j, float marche, bool bouge, bool sol, bool cache);

		// Vue F5 et autres joueurs : l'objet reste dans la main même quand on ne s'en sert pas.
		private static PlayerBody.Pose Corps(OrigCorps orig, PlayerBody soi, Player j, float marche, bool bouge, bool sol, bool cache)
		{
			PlayerBody.Pose p = orig(soi, j, marche, bouge, sol, cache);
			Item o = j?.HeldItem;
			if (p == null || cache || p.Use != null || p.ItemTexture != null || o == null || o.IsAir || !Reglages.Moi.ObjetEnMain || j.itemAnimation > 0)
				return p;
			Main.instance.LoadItem(o.type);
			Texture2D t = Terraria.GameContent.TextureAssets.Item[o.type]?.Value;
			if (t == null || t.IsDisposed)
				return p;
			Rectangle f = Main.itemAnimations[o.type]?.GetFrame(t) ?? t.Bounds;
			(p.ItemTexture, p.ItemType, p.ItemFrame) = (t, o.type, f);
			bool outil = o.pick > 0 || o.axe > 0 || o.hammer > 0 || o.damage > 0 && o.useStyle != ItemUseStyleID.Shoot || Item.staff[o.type];
			int cote = Math.Max(f.Width, f.Height);
			if (outil)
				(p.ItemOrigin, p.ItemTurn, p.ItemScale) = (new Vector2(f.Width * 0.14f, f.Height * 0.14f), 0.45f, Math.Clamp(o.scale, 0.5f, 1.6f) * Math.Min(1f, 40f / cote));
			else if (o.damage > 0 || o.type == ItemID.PortalGun)
				(p.ItemOrigin, p.ItemTurn, p.ItemScale) = (new Vector2(f.Width * (f.Height > f.Width ? 0.5f : 0.3f), f.Height * 0.5f), 0.15f, Math.Min(1f, 40f / cote));
			else
				(p.ItemOrigin, p.ItemTurn, p.ItemScale) = (new Vector2(f.Width * 0.5f, f.Height * 0.35f), 0f, 12f / Math.Max(12, cote));
			return p;
		}

		public override void Unload() { foreach (var (id, t) in Origines) Terraria.GameContent.TextureAssets.Item[id] = t; Origines.Clear(); Plats.Clear(); Objets.Clear(); Mobs.Clear(); }

		private byte[] Lire(string nom)
		{
			if (Path.GetFileName(nom) != nom)
				throw new Exception("nom de fichier interdit");
			string dehors = Path.Combine(Main.SavePath, "Foueville", "modeles", nom);
			return File.Exists(dehors) ? File.ReadAllBytes(dehors) : Mod.GetFileBytes("Modeles/" + nom);
		}

		private void Poser(string nom, string[] a)
		{
			BoxModel m = BoxModel.Read(Lire(nom), out string erreur) ?? throw new Exception(erreur);
			if (a[0] == "objet")
				Objets[ItemID.Search.GetId(a[1])] = m;
			else if (a[0] == "meuble")
			{
				var liste = (IList)typeof(ModelFiles).GetField("Entries", Jeu.Tout).GetValue(null);
				liste.Add(new ModelEntry { File = nom, Tile = a[1], Style = int.Parse(a[2]), Units = float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture), Model = m });
				typeof(ModelFiles).GetField("_byTile", Jeu.Tout)?.SetValue(null, null);
			}
			else
				throw new Exception("sorte inconnue : " + a[0]);
			Mod.Logger.Info($"Modèle {nom} : {m.Boxes.Length} cubes pour {a[1]}");
		}

		private static HeldMesh Objet(OrigObjet orig, int objet, Color[] pixels, int large, int haut)
		{
			if (Sculptes.TryGetValue(objet, out var sculpte))
				return Sculpte(sculpte, large, haut, objet != ItemID.PortalGun);
			if (Objets.TryGetValue(objet, out BoxModel m))
			{
				HeldMesh h = ItemSculpt.Placed(m, large, haut);
				h.Length = 0f;
				if (h.Quads > 0)
					return h;
			}
			if (ItemID.Sets.Yoyo[objet] && Toupies.EnMain(pixels, large, haut) is { Quads: > 0 } yoyo)
				return yoyo;
			// Nos haches sont dessinées tranchant à gauche ; en main il doit être devant.
			if (Origines.ContainsKey(objet) && large == haut && ContentSamples.ItemsByType[objet].axe > 0)
			{
				var tourne = new Color[large * haut];
				for (int y = 0; y < haut; y++)
					for (int x = 0; x < large; x++)
						tourne[large - 1 - y + (haut - 1 - x) * large] = pixels[x + y * large];
				pixels = tourne;
			}
			return Plat(objet, pixels, large, haut) ? Fine(pixels, large, haut) : orig(objet, pixels, large, haut);
		}

		// Objets sculptés à la main (fusil à portails) : des pavés déjà peints, prêts à tenir.
		private static readonly Dictionary<int, (Vector3[] P, Color[] C)> Sculptes = new();

		private delegate HeldHold OrigTenue(in HeldItemFacts o);
		private delegate HeldHold HookTenue(OrigTenue orig, in HeldItemFacts o);

		private void LireObjets()
		{
			using var r = new BinaryReader(new MemoryStream(Mod.GetFileBytes("Modeles/objets.bin")));
			for (int n = r.ReadInt32(); n > 0; n--)
			{
				int id = r.ReadInt32(), q = r.ReadInt32();
				var p = new Vector3[q * 4];
				var c = new Color[q];
				for (int i = 0; i < q; i++)
				{
					for (int j = 0; j < 4; j++) p[i * 4 + j] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
					c[i] = new Color(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
				}
				Sculptes[id] = (p, c);
			}
		}

		private static HeldMesh Sculpte((Vector3[] P, Color[] C) s, int large, int haut, bool image)
		{
			Vector3 bas = new(float.MaxValue), dessus = new(float.MinValue);
			foreach (Vector3 v in s.P) (bas, dessus) = (Vector3.Min(bas, v), Vector3.Max(dessus, v));
			Vector3 milieu = (bas + dessus) * 0.5f, t = dessus - bas;
			int cote = Math.Max(large, haut);
			float grand = Math.Max(t.X, Math.Max(t.Y, t.Z)), pas = HeldItemPose.PixelSize(cote), k = pas * cote / grand * (image ? 1f : 0.5f); // les parapluies gardent la taille et la place de leur image
			var p = new Vector3[s.P.Length];
			for (int i = 0; i < p.Length; i++) p[i] = (s.P[i] - milieu) * k + (image ? Vector3.Zero : new Vector3(0.1f, -0.03f, 0f) * pas * cote);
			return new HeldMesh { Corners = p, Colours = (Color[])s.C.Clone(), Quads = s.C.Length, Wide = large, Tall = haut, Cell = pas, Length = 0f, Grip = new Vector2(-large * 0.5f * pas + 2.5f * pas, -haut * 0.5f * pas + 2.5f * pas) };
		}

		// Comme dans Minecraft : outils, épées et arcs restent l'image du jeu, avec juste une petite épaisseur. Tout le reste de ce qui tire a un vrai volume.
		private static bool Plat(int objet, Color[] pixels, int large, int haut)
		{
			if (Plats.TryGetValue(objet, out bool plat))
				return plat;
			if (!ContentSamples.ItemsByType.TryGetValue(objet, out Item o))
				return false;
			// Une image pas tout à fait en diagonale reste un outil : on le lui dit, sinon elle passe pour un bibelot.
			bool outil = o.pick > 0 || o.axe > 0 || o.hammer > 0;
			// Tout ce qui frappe en tournant dans la main est une lame, même si son nom ou son tir trompe le jeu (épée à rayon, faucille...).
			bool lame = o.damage > 0 && !o.noUseGraphic && o.CountsAsClass(DamageClass.Melee) && (o.useStyle is ItemUseStyleID.Swing or ItemUseStyleID.Thrust or ItemUseStyleID.Rapier);
			if (o.consumable && !outil) // les grenades se lancent : elles ont un volume
				return Plats[objet] = false;
			return Plats[objet] = lame || Origines.ContainsKey(objet) || ItemKinds.ShapeOf(o, outil || ItemSculpt.Diagonal(pixels, large, haut), large, haut) is ItemShape.Sword or ItemShape.Pick or ItemShape.Axe or ItemShape.Hammer or ItemShape.Bow;
		}

		private static readonly Dictionary<int, bool> Plats = new();
		public static bool EstPlat(int objet) => Plats.TryGetValue(objet, out bool plat) && plat;

		private static HeldMesh Fine(Color[] pixels, int large, int haut)
		{
			HeldMesh h = HeldItemMesh.Sprite(pixels, large, haut, 96, false);
			float bas = float.MaxValue, dessus = float.MinValue;
			foreach (Vector3 c in h.Corners)
				(bas, dessus) = (Math.Min(bas, c.Z), Math.Max(dessus, c.Z));
			float milieu = (bas + dessus) * 0.5f, k = h.Cell * 1.1f / Math.Max(0.0001f, dessus - bas);
			for (int i = 0; i < h.Corners.Length; i++)
				h.Corners[i].Z = (h.Corners[i].Z - milieu) * k;
			return h;
		}

		private static bool Mob(OrigMob orig, int npc, out ModelTable.Entry e) => Mobs.TryGetValue(npc, out e) || orig(npc, out e);
	}

	// Slime : un gros cube de gelée arrondi, avec un cœur plus foncé visible au travers. Les couleurs viennent de l'image
	// de Terraria, donc les slimes verts, violets, etc. gardent leur teinte.
	public class Slime : BodyPlan
	{
		public override void Parts(BlockModel.Picture p, int pose, List<BlockModel.Part> parts) { }

		public override BlockModel.Built Forge(BlockModel.Picture p, int pose)
		{
			var tons = new List<(float clair, Vector2 uv)>();
			for (int y = 1; y < p.Height; y += 2)
				for (int x = 1; x < p.Width; x += 2)
					if (p.Solid(x, y))
					{
						Color c = p.At(x, y);
						tons.Add((c.R * 0.3f + c.G * 0.59f + c.B * 0.11f, p.Uv(x + 0.5f, y + 0.5f)));
					}
			if (tons.Count < 8)
				return null;
			tons = tons.OrderBy(t => t.clair).ToList();
			Vector2 Ton(float k) => tons[(int)(k * (tons.Count - 1))].uv;
			bool ecrase = pose == 1;
			int l = ecrase ? 16 : 14, h = ecrase ? 9 : 11;
			var s = new List<VertexPositionColorTexture>();
			// Le cœur d'abord, la gelée par-dessus : elle se mélange avec ce qui est déjà dessiné.
			int cl = l - 8, ch = h - 5;
			Volume(s, cl, ch, 2, (x, y, z) => true, (x, y, z, face) => Ton(y == ch - 1 ? 0.3f : 0.08f), 255);
			Volume(s, l, h, 0, (x, y, z) =>
			{
				int bx = Math.Min(x, l - 1 - x), bz = Math.Min(z, l - 1 - z), by = h - 1 - y;
				return !(bx == 0 && bz == 0) && !(by == 0 && Math.Min(bx, bz) < 2) && !(by == 1 && Math.Min(bx, bz) < 1) && !(by == 0 && bx + bz < 5) && !(y == 0 && Math.Min(bx, bz) < 1);
			}, (x, y, z, face) =>
			{
				int bx = Math.Min(x, l - 1 - x), bz = Math.Min(z, l - 1 - z);
				if (y == 0) return Ton(0.02f);
				// Reflet en haut à gauche de chaque face, comme sur l'image d'origine.
				int long_ = face < 2 ? z : x;
				if (face != 2 && face != 3 && (y == h - 3 && long_ is >= 2 and <= 4 || y == h - 4 && long_ == 2)) return Ton(1f);
				if (face == 2 && x is >= 3 and <= 5 && z is >= 3 and <= 4) return Ton(1f);
				if (y == h - 1) return Ton(0.85f);
				if (bx == 0 && bz <= 1 || bz == 0 && bx <= 1) return Ton(0.3f);
				return Ton(y < 3 ? 0.4f : y > h - 4 ? 0.75f : 0.6f);
			}, 195);
			var b = new SpriteBody.Body { Vertices = s.ToArray(), Quads = s.Count / 4, HalfWidth = l, HalfDepth = l, Height = 2 * h };
			return new BlockModel.Built { Body = b, Min = new Vector3(-l, 0, -l), Max = new Vector3(l, 2 * h, l), Step = 1 };
		}

		private static readonly Vector3[] Normales = { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ };

		// Cubes de 2 pixels ; seules les faces visibles de l'extérieur sont gardées.
		private static void Volume(List<VertexPositionColorTexture> s, int l, int h, int bas, Func<int, int, int, bool> plein, Func<int, int, int, int, Vector2> ton, byte alpha)
		{
			bool Plein(int x, int y, int z) => x >= 0 && y >= 0 && z >= 0 && x < l && y < h && z < l && plein(x, y, z);
			for (int x = 0; x < l; x++)
				for (int y = 0; y < h; y++)
					for (int z = 0; z < l; z++)
					{
						if (!Plein(x, y, z))
							continue;
						for (int f = 0; f < 6; f++)
						{
							Vector3 n = Normales[f];
							if (Plein(x + (int)n.X, y + (int)n.Y, z + (int)n.Z))
								continue;
							float o = f < 2 ? 0.84f : f == 2 ? 1f : f == 3 ? 0.62f : 0.93f;
							var c = new Color(o, o, o) * (alpha / 255f);
							Vector3 a = new Vector3(x - l * 0.5f, y + bas, z - l * 0.5f);
							int i = f / 2, u = (i + 1) % 3, v = (i + 2) % 3;
							Vector3 du = Axe(u), dv = Axe(v);
							if (f % 2 == 0) a += Axe(i);
							Vector2 t = ton(x, y, z, f);
							bool plus = f % 2 == 0;
							s.Add(new(a * 2f, c, t));
							s.Add(new((a + (plus ? dv : du)) * 2f, c, t));
							s.Add(new((a + du + dv) * 2f, c, t));
							s.Add(new((a + (plus ? du : dv)) * 2f, c, t));
						}
					}
		}

		private static Vector3 Axe(int i) => i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ;
	}
}
