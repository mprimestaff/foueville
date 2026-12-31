using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace Foueville
{
	// Panneaux bleu et or : la prise en main de Minecraft, le look de Terraria.
	public static class Dessin
	{
		public static readonly Color Fond = new(58, 72, 144), Bord = new(17, 21, 44), Clair = new(111, 128, 204), Sombre = new(29, 36, 80), Case = new(85, 104, 184), CaseClair = new(125, 144, 226);

		public static void Plein(SpriteBatch sb, Rectangle r, Color c) => sb.Draw(TextureAssets.MagicPixel.Value, r, new Rectangle(0, 0, 1, 1), c);

		// Rectangle aux coins coupés, façon pixel art.
		public static void Rond(SpriteBatch sb, Rectangle r, Color c, int coin = 4)
		{
			Plein(sb, new Rectangle(r.X + coin, r.Y, r.Width - 2 * coin, r.Height), c);
			Plein(sb, new Rectangle(r.X, r.Y + coin, coin, r.Height - 2 * coin), c);
			Plein(sb, new Rectangle(r.Right - coin, r.Y + coin, coin, r.Height - 2 * coin), c);
			int k = coin / 2;
			foreach (int x in new[] { r.X + k, r.Right - coin })
				foreach (int y in new[] { r.Y + k, r.Bottom - coin })
					Plein(sb, new Rectangle(x, y, coin - k, coin - k), c);
		}

		private static Rectangle Reduit(Rectangle r, int n) => new(r.X + n, r.Y + n, r.Width - 2 * n, r.Height - 2 * n);

		public static void Panneau(SpriteBatch sb, Rectangle r, float a = 1f)
		{
			Rond(sb, r, Bord * a, 6);
			Rond(sb, Reduit(r, 3), Clair * a);
			Rond(sb, Reduit(r, 6), Fond * a);
		}

		public static void Creux(SpriteBatch sb, Rectangle r)
		{
			Rond(sb, r, Bord);
			Rond(sb, Reduit(r, 3), Sombre);
		}

		public static void CaseObjet(SpriteBatch sb, Rectangle r, bool choisie = false, float a = 1f)
		{
			Rond(sb, r, (choisie ? Jeu.Or : Bord) * a);
			Rond(sb, Reduit(r, choisie ? 4 : 3), CaseClair * a, 2);
			Rond(sb, Reduit(r, choisie ? 6 : 5), Case * a, 2);
		}

		public static void Texte(SpriteBatch sb, string t, float x, float y, Color? c = null, float e = 1f, float ancre = 0f) => Utils.DrawBorderString(sb, t, new Vector2(x, y), c ?? Color.White, e, ancre);

		public static float Large(string t, float e = 1f) => FontAssets.MouseText.Value.MeasureString(t).X * e;

		// Un geste qu'on ne rattrape pas demande un second clic, dans les trois secondes.
		private static string _cle;
		private static uint _quand;
		public static bool BoutonSur(SpriteBatch sb, Rectangle r, string t, Color c, string cle, bool sur = true)
		{
			bool arme = sur && _cle == cle && Main.GameUpdateCount - _quand < 180;
			if (!Bouton(sb, r, arme ? "Sûr ?" : t, arme ? new Color(190, 60, 60) : c)) return false;
			Main.mouseLeftRelease = false;
			if (arme || !sur) { _cle = null; return true; }
			(_cle, _quand) = (cle, Main.GameUpdateCount);
			return false;
		}

		public static bool Bouton(SpriteBatch sb, Rectangle r, string t, Color c)
		{
			bool dessus = r.Contains(Main.mouseX, Main.mouseY);
			Rond(sb, r, Bord);
			Rond(sb, Reduit(r, 3), Color.Lerp(c, Color.White, 0.35f));
			Rond(sb, Reduit(r, 5), dessus ? Color.Lerp(c, Color.White, 0.12f) : c);
			Texte(sb, t, r.Center.X, r.Y + r.Height / 2 - 11, null, 1f, 0.5f);
			if (dessus)
				Main.LocalPlayer.mouseInterface = true;
			return dessus && Main.mouseLeft && Main.mouseLeftRelease;
		}
	}
}
