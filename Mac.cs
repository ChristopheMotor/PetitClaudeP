// Venu de la version Mac (branche version-mac) et adapté à Windows :
// ses skins (des costumes inspirés des personnages de Peep), le mode balle rebondissante, la vitesse, le plafond,
// la cachette pendant les vidéos (il fait le guet dans le coin et te fait coucou quand Claude a fini),
// le mode streaming, les petits écrans quand plusieurs sessions de Claude travaillent,
// et le branchement à Claude Code depuis son menu.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// ---------- Ses skins : des costumes sur le petit Claude ----------
// Il garde toujours sa forme à lui ; chaque skin est un déguisement inspiré d'un personnage de Peep
// (github.com/jclasley/peep, de jclasley), l'idée venant de la version Mac.
class Skin
{
    public string Id, Name, Theme, Line;
    public uint Body = 0xD97757, Legs = 0xD97757, Eyes = 0x1A1716; // ses couleurs
    // Un contour plus foncé autour de son corps, pour qu'il se voie aussi sur un fond clair (pas pour le classique)
    public bool Outlined { get { return Id != "classique"; } }
    public uint Outline
    {
        get
        {
            uint r = (Body >> 16) & 0xFF, g = (Body >> 8) & 0xFF, b = Body & 0xFF;
            double k = r + g + b > 600 ? 0.62 : 0.55;
            return ((uint)(r * k) << 16) | ((uint)(g * k) << 8) | (uint)(b * k);
        }
    }

    // Sa forme ne change pas : ces repères sont ceux du petit Claude classique
    public double TopRow { get { return 0; } }
    public double PeekRow { get { return 3.2; } }
    public double HandsRow { get { return -1.8; } }
    public double LurkRow { get { return 2.6; } }
    public double LurkRise { get { return (LurkRow - TopRow) / (PeekRow - TopRow); } }

    public static readonly string[] Themes = { "", "Rêveur", "Mignon", "Cyber", "Fantastique", "Scientifique", "Saisons" };

    public static readonly List<Skin> All = new List<Skin>
    {
        new Skin { Id = "classique", Name = "Classique", Theme = "", Line = "Retour aux sources !" },
        new Skin { Body = 0xF4F7FB, Legs = 0xD6E0EE, Eyes = 0x2B2118, Id = "nuage", Name = "Nuage", Theme = "Rêveur", Line = "J'ai mon petit nuage rien qu'à moi." },
        new Skin { Body = 0xFBF3E8, Legs = 0xE8DCC8, Eyes = 0x2B2118, Id = "champignon", Name = "Champignon", Theme = "Rêveur", Line = "Je pousse, je pousse !" },
        new Skin { Body = 0xFBF8F4, Legs = 0xF2E6E0, Eyes = 0x2B2118, Id = "lapin", Name = "Lapin", Theme = "Mignon", Line = "Hop, hop, hop !" },
        new Skin { Body = 0xC9CED6, Legs = 0x8D96A3, Eyes = 0x141B2D, Id = "robot", Name = "Robot", Theme = "Cyber", Line = "Bip boup. Mise à jour terminée." },
        new Skin { Body = 0x1F2A44, Legs = 0x3A4A6E, Eyes = 0xE6F7FF, Id = "orbite", Name = "Orbite", Theme = "Cyber", Line = "Décollage imminent !" },
        new Skin { Body = 0x6CBF6A, Legs = 0x3F8F4F, Eyes = 0x1A1716, Id = "dragon", Name = "Dragon", Theme = "Fantastique", Line = "Grrr ! Mais je suis gentil, hein." },
        new Skin { Body = 0xD97757, Legs = 0x3C3489, Eyes = 0x1A1716, Id = "sorcier", Name = "Sorcier", Theme = "Fantastique", Line = "Abracadabra !" },
        new Skin { Body = 0xE8855C, Legs = 0xD97757, Eyes = 0x1A1716, Id = "atome", Name = "Atome", Theme = "Scientifique", Line = "Je déborde d'énergie !" },
        new Skin { Body = 0xD97757, Legs = 0x3A4A6E, Eyes = 0x1A1716, Id = "fiole", Name = "Fiole", Theme = "Scientifique", Line = "Ça pétille !" },
        new Skin { Body = 0xE8822A, Legs = 0xC2621B, Eyes = 0xFFD25A, Id = "citrouille", Name = "Citrouille", Theme = "Saisons", Line = "Bouh ! Je t'ai fait peur ?" },
        new Skin { Body = 0xF4F7FB, Legs = 0xD6E0EE, Eyes = 0x2B2118, Id = "bonhomme", Name = "Bonhomme de neige", Theme = "Saisons", Line = "Brrr, il fait frais." },
        new Skin { Body = 0x3F9B4F, Legs = 0x8A5A3B, Eyes = 0x1A1716, Id = "sapin", Name = "Sapin", Theme = "Saisons", Line = "Mon beau sapin !" },
        new Skin { Body = 0xBFE0F5, Legs = 0x85B7EB, Eyes = 0x2B2118, Id = "flocon", Name = "Flocon", Theme = "Saisons", Line = "Je suis unique, comme tous les flocons." },
    };

    public static Skin Named(string id) { return All.FirstOrDefault(s => s.Id == id) ?? All[0]; }

    static readonly string[] BodyShape = { "..XXXXXXX..", "..XXXXXXX..", "..XXXXXXX..", "XXXXXXXXXXX", "..XXXXXXX..", "..XXXXXXX.." };

    // Une vignette pour le menu : le petit Claude avec son costume
    public Image Icon(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            float p = size / 15f, ox = p * 2f, oy = p * 5f;
            var b = Costumes.B(this.Body);
            for (int r = 0; r < BodyShape.Length; r++) for (int c = 0; c < 11; c++) if (BodyShape[r][c] == 'X') g.FillRectangle(b, ox + c * p, oy + r * p, p, p);
            for (int i = 0; i < 4; i++) g.FillRectangle(Costumes.B(Legs), ox + (2 + 2 * i) * p, oy + 6 * p, p, 2 * p);
            Costumes.DrawUnder(g, Id, ox, oy, p, 0, 1);
            var e = Costumes.B(Eyes);
            g.FillRectangle(e, ox + 3 * p, oy + p, p, 2 * p); g.FillRectangle(e, ox + 7 * p, oy + p, p, 2 * p);
            Costumes.DrawOver(g, Id, ox, oy, p, 0, 0, false, false);
        }
        return bmp;
    }
}

// Les costumes, dessinés en pixels du petit Claude (colonnes 0 à 10, lignes 0 à 8 ; au-dessus de sa tête, lignes négatives).
// « Under » : sur son corps (ventre, robe, blouse, côtes…), dessiné juste après le corps.
// « Over » : par-dessus tout (chapeaux, oreilles, ailes, fiole…).
static class Costumes
{
    static readonly Dictionary<uint, SolidBrush> brushes = new Dictionary<uint, SolidBrush>();
    public static SolidBrush B(uint rgb)
    {
        SolidBrush b;
        if (!brushes.TryGetValue(rgb, out b)) { b = new SolidBrush(Color.FromArgb(unchecked((int)(0xFF000000u | rgb)))); brushes[rgb] = b; }
        return b;
    }

    const uint white = 0xF4F7FB, cream = 0xFBF3E8, pink = 0xF49C9C, dark = 0x2B2118, blue = 0x85B7EB, gold = 0xFAC775, star = 0xFFD25A;

    static Action<uint, double, double, double, double> Pen(Graphics g, float ox, float oy, float S)
    {
        return (c, x, y, w, h) => g.FillRectangle(B(c), (float)(ox + x * S), (float)(oy + y * S), (float)(w * S), (float)(h * S));
    }

    public static void DrawUnder(Graphics g, string id, float ox, float oy, float S, int f, int dir)
    {
        var px = Pen(g, ox, oy, S);
        switch (id)
        {
            case "nuage": // tout doux : un peu d'ombre en bas, des joues roses
                px(0xD6E0EE, 2, 5.2, 7, 0.8); px(0xE6ECF5, 8.2, 0.4, 0.8, 5);
                px(pink, 2.4, 3.1, 0.9, 0.5); px(pink, 7.7, 3.1, 0.9, 0.5);
                break;
            case "champignon": // un pied de champignon crème, un peu plus foncé en bas
                px(0xE8DCC8, 2, 4.8, 7, 1.2); px(0xEFE5D3, 8.2, 0, 0.8, 5);
                break;
            case "lapin": // tout blanc, un ventre rose pâle et une petite queue en pompon
                px(0xFDE8EC, 3.6, 3.6, 3.8, 2.2);
                px(pink, 2.4, 3.1, 0.9, 0.5); px(pink, 7.7, 3.1, 0.9, 0.5);
                if (dir > 0) { px(0xFFFFFF, 0.9, 4.0, 1.3, 1.3); px(0xE6ECF5, 0.9, 4.9, 1.3, 0.4); }
                else { px(0xFFFFFF, 8.8, 4.0, 1.3, 1.3); px(0xE6ECF5, 8.8, 4.9, 1.3, 0.4); }
                break;
            case "robot": // du métal, des boulons, un voyant qui clignote sur la poitrine
                px(0x8D96A3, 2, 3.9, 7, 0.25); px(0xA9B1BC, 8.3, 0, 0.7, 6);
                px(dark, 2.3, 4.3, 0.4, 0.4); px(dark, 8.3, 4.3, 0.4, 0.4); px(dark, 2.3, 5.4, 0.4, 0.4); px(dark, 8.3, 5.4, 0.4, 0.4);
                px((f / 25) % 2 == 0 ? 0xE24B4Au : 0x4FE3E8u, 4.9, 4.4, 1.2, 0.8);
                break;
            case "orbite": // une combinaison bleu nuit avec une ceinture rose et un hublot
                px(0x3A4A6E, 2.6, 0.3, 1.4, 0.6);
                px(0xE255A1, 2, 3.6, 7, 0.45);
                px(0xC9CED6, 4.6, 4.3, 1.8, 1.4); px(0x4FE3E8, 4.9, 4.6, 1.2, 0.8);
                break;
            case "dragon": // un ventre crème, des écailles, et une queue avec une pointe orange
                px(cream, 3.6, 3.6, 3.8, 2.4); px(0xE8DCC8, 3.6, 4.4, 3.8, 0.2); px(0xE8DCC8, 3.6, 5.2, 3.8, 0.2);
                px(0x5BAE5A, 2.4, 1.0, 0.5, 0.5); px(0x5BAE5A, 8.1, 1.4, 0.5, 0.5);
                if (dir > 0) { px(0x6CBF6A, -0.6, 4.6, 2.6, 0.8); px(0x6CBF6A, -1.4, 4.0, 1.0, 0.8); px(0xD97757, -2.0, 3.4, 0.9, 0.8); }
                else { px(0x6CBF6A, 9.0, 4.6, 2.6, 0.8); px(0x6CBF6A, 11.4, 4.0, 1.0, 0.8); px(0xD97757, 12.1, 3.4, 0.9, 0.8); }
                break;
            case "sorcier": // une grande robe violette étoilée, et une barbe blanche
                px(0x8E7CF0, 0, 3, 11, 1); px(0x8E7CF0, 2, 4, 7, 2); px(0x6E5CD0, 2, 5.6, 7, 0.4);
                px(gold, 3.0, 4.6, 0.45, 0.45); px(gold, 7.2, 4.2, 0.45, 0.45); px(gold, 5.6, 5.1, 0.35, 0.35);
                px(0xEDEBF8, 3.6, 2.9, 3.8, 0.8); px(0xEDEBF8, 4.1, 3.6, 2.8, 0.8); px(0xEDEBF8, 4.8, 4.3, 1.4, 0.7);
                break;
            case "atome": // il brille d'énergie
                px(0xF0A07E, 2.6, 0.3, 1.6, 0.6); px(0xF0A07E, 2.3, 1.0, 0.5, 1.2);
                px(0xC85A35, 2, 5.4, 7, 0.6);
                break;
            case "fiole": // une blouse blanche de labo, avec une poche et un stylo
                px(white, 0, 3, 11, 1); px(white, 2, 4, 7, 2);
                px(0xD6E0EE, 5.4, 3.0, 0.2, 3.0); px(0xD6E0EE, 3.4, 3.0, 1.0, 0.5); px(0xD6E0EE, 6.6, 3.0, 1.0, 0.5);
                px(0xD6E0EE, 6.4, 4.4, 1.6, 1.1); px(0x378ADD, 6.7, 4.0, 0.3, 0.8);
                px(0xC9CED6, 4.9, 4.2, 0.35, 0.35); px(0xC9CED6, 4.9, 5.1, 0.35, 0.35);
                break;
            case "citrouille": // une vraie citrouille : des côtes, et une bouche qui s'illumine
                px(0xC2621B, 3.4, 0, 0.35, 6); px(0xC2621B, 7.25, 0, 0.35, 6); px(0xC2621B, 2, 5.6, 7, 0.4);
                uint glow = f % 40 < 20 ? star : gold;
                px(glow, 3.6, 3.5, 3.8, 0.6); px(0xE8822A, 4.4, 3.5, 0.5, 0.3); px(0xE8822A, 6.0, 3.5, 0.5, 0.3);
                break;
            case "bonhomme": // de la neige, des boutons en charbon
                px(0xD6E0EE, 8.2, 0.4, 0.8, 5.6); px(0xD6E0EE, 2, 5.4, 7, 0.6);
                px(dark, 5.25, 4.3, 0.5, 0.5); px(dark, 5.25, 5.2, 0.5, 0.5);
                break;
            case "sapin": // des branches, une guirlande dorée et des boules
                px(0x2E7A3D, 2, 1.9, 7, 0.35); px(0x2E7A3D, 2, 3.9, 7, 0.35); px(0x2E7A3D, 2, 5.6, 7, 0.4);
                for (int i = 0; i < 6; i++) px(gold, 2.3 + i * 1.1, 2.6 + (i % 2) * 0.35, 0.5, 0.3);
                var balls = new uint[] { 0xE24B4A, gold, 0x378ADD };
                var spots = new[] { new[] { 2.8, 4.5 }, new[] { 5.0, 4.9 }, new[] { 7.4, 4.4 }, new[] { 4.0, 0.4 }, new[] { 7.6, 0.6 } };
                for (int i = 0; i < spots.Length; i++) px(balls[(i + f / 24) % 3], spots[i][0], spots[i][1], 0.55, 0.5);
                break;
            case "flocon": // de la glace, avec des reflets de givre
                px(0xFFFFFF, 2.6, 0.4, 1.4, 0.4); px(0xFFFFFF, 2.4, 0.9, 0.4, 1.0);
                px(0xDDEFF5, 7.2, 4.4, 1.2, 0.3); px(0xDDEFF5, 3.2, 5.0, 1.0, 0.3);
                px(0x9CCBEA, 2, 5.5, 7, 0.5);
                break;
        }
    }

    public static void DrawOver(Graphics g, string id, float ox, float oy, float S, int f, double look, bool eyesClosed, bool airborne)
    {
        var px = Pen(g, ox, oy, S);
        switch (id)
        {
            case "nuage": // des petites bosses de nuage sur la tête, et parfois une goutte de pluie
            {
                px(white, 2.4, -0.6, 2.2, 0.8); px(white, 4.6, -1.0, 2.6, 1.2); px(white, 7.0, -0.5, 1.8, 0.7);
                int k = f % 90;
                if (k < 30) px(0x378ADD, 9.6, 3.0 + k / 30.0 * 4.5, 0.3, 0.6);
                break;
            }
            case "champignon": // un chapeau de champignon rouge à pois
                px(0xE0533D, 1.6, -2.2, 7.8, 0.8); px(0xE0533D, 0.6, -1.5, 9.8, 0.8); px(0xE0533D, 0, -0.8, 11, 1.4);
                px(0xB23A2A, 0.4, 0.5, 10.2, 0.35);
                px(cream, 2.6, -1.7, 1.1, 0.8); px(cream, 6.4, -2.1, 1.3, 0.8); px(cream, 8.7, -1.0, 1.0, 0.7); px(cream, 4.6, -0.8, 0.9, 0.6); px(cream, 0.9, -0.5, 0.7, 0.5);
                break;
            case "lapin": // de grandes oreilles de lapin (la droite se plie de temps en temps) et un nez rose
                px(cream, 2.6, -3.9, 1.6, 4.1); px(pink, 3.0, -3.4, 0.8, 3.2);
                if (f % 140 < 12) { px(cream, 6.8, -2.0, 1.6, 2.2); px(cream, 7.6, -2.7, 1.8, 0.9); px(pink, 7.2, -1.6, 0.8, 1.6); }
                else { px(cream, 6.8, -3.9, 1.6, 4.1); px(pink, 7.2, -3.4, 0.8, 3.2); }
                px(pink, 5.15, 2.9, 0.7, 0.45);
                break;
            case "robot": // un casque, une visière sombre où brillent ses yeux, une antenne qui clignote
            {
                const uint m = 0xC9CED6, md = 0x8D96A3;
                px(md, 5.2, -2.4, 0.6, 1.4); px((f / 20) % 2 == 0 ? 0xD97757u : 0xF0A07Eu, 4.9, -3.1, 1.2, 0.8);
                px(m, 1.6, -1.1, 7.8, 1.2); px(md, 2.2, -0.3, 6.6, 0.3);
                px(0x141B2D, 2.3, 0.6, 6.4, 2.2);
                px(0x2E4A6B, 2.4 + (f / 3) % 6, 0.6, 0.3, 2.2);
                foreach (double ec in new[] { 3.0, 7.0 })
                    if (eyesClosed) px(0x4FE3E8, ec, 1.9, 1, 0.35); else px(0x4FE3E8, ec + look, 1.0, 1, 1.4);
                break;
            }
            case "orbite": // un bonnet à hélice, et une petite flamme de fusée quand il vole
                px(0x1F2A44, 2.0, -1.1, 7.0, 1.2); px(0xE255A1, 2.0, -0.2, 7.0, 0.3);
                px(0x8D96A3, 5.2, -1.9, 0.6, 0.8);
                if (f % 4 < 2) px(0xC9CED6, 2.6, -2.2, 5.8, 0.35); else px(0xC9CED6, 4.0, -2.2, 3.0, 0.35);
                if (airborne) { px(0xF0A07E, 4.2, 8.0, 2.6, 0.5); if (f % 3 > 0) px(gold, 4.8, 8.5, 1.4, 0.5); if (f % 3 == 2) px(gold, 5.2, 9.0, 0.6, 0.4); }
                break;
            case "dragon": // des cornes, des piques, des ailes qui battent et un peu de fumée
            {
                const uint gd = 0x3F8F4F;
                px(cream, 2.6, -1.4, 0.7, 1.4); px(cream, 7.7, -1.4, 0.7, 1.4);
                px(gd, 3.9, -0.7, 0.8, 0.7); px(gd, 5.1, -1.0, 0.8, 1.0); px(gd, 6.3, -0.7, 0.8, 0.7);
                double wy = f % 32 < 16 ? 0.4 : 1.2;
                for (int j = 0; j < 4; j++) { px(gd, -0.5 - j * 0.45, wy + j * 0.6, 0.6 + j * 0.45, 0.6); px(gd, 10.9, wy + j * 0.6, 0.6 + j * 0.45, 0.6); }
                int k = f % 110;
                if (k < 24) { double t = k / 24.0; px(0xB4B2A9, 9.4 + t * 1.6, 2.6 - t * 2.4, 0.5, 0.5); px(0xD3D1C7, 9.9 + t * 1.6, 2.2 - t * 2.4, 0.4, 0.4); }
                break;
            }
            case "sorcier": // un grand chapeau pointu violet, avec une étoile qui scintille
                px(0x3C3489, 0.2, -0.5, 10.6, 0.7);
                for (int i = 0; i < 6; i++) { double w = 7 - i * 1.15, cx = 5.5 + i * 0.25; px(0x3C3489, cx - w / 2, -1.1 - i * 0.6, w, 0.62); }
                px(gold, 2.1, -1.1, 6.8, 0.35);
                px(gold, 6.4, -2.8, 0.5, 0.5);
                if (f % 40 < 20) { px(gold, 5.9, -2.8, 0.5, 0.5); px(gold, 6.9, -2.8, 0.5, 0.5); px(gold, 6.4, -3.3, 0.5, 0.5); px(gold, 6.4, -2.3, 0.5, 0.5); }
                break;
            case "atome": // des électrons qui tournent autour de lui
                for (int k = 0; k < 3; k++)
                {
                    double ph = k * Math.PI / 3;
                    Func<double, double[]> pos = u => new[] {
                        5.5 + 6.6 * Math.Cos(u) * Math.Cos(ph) - 2.0 * Math.Sin(u) * Math.Sin(ph),
                        3.2 + 3.4 * Math.Cos(u) * Math.Sin(ph) + 1.6 * Math.Sin(u) * Math.Cos(ph) };
                    for (int s = 0; s < 60; s += 3) { var q = pos(s / 60.0 * 6.283); px(blue, q[0] - 0.12, q[1] - 0.12, 0.25, 0.25); }
                    var e = pos(f * 0.09 + k * 2.1);
                    px(0x185FA5, e[0] - 0.35, e[1] - 0.35, 0.7, 0.7);
                }
                break;
            case "fiole": // des lunettes de labo sur le front, et une fiole qui pétille dans la main
                px(dark, 1.8, -0.2, 7.4, 0.4);
                px(dark, 2.6, -0.8, 2.0, 1.4); px(0xDDEFF5, 2.85, -0.55, 1.5, 0.9);
                px(dark, 6.4, -0.8, 2.0, 1.4); px(0xDDEFF5, 6.65, -0.55, 1.5, 0.9);
                px(0xB5D4F4, 10.9, 1.1, 1.2, 0.4); px(0xDDEFF5, 11.1, 1.5, 0.8, 1.1);
                px(0xDDEFF5, 10.4, 2.6, 2.2, 0.6); px(0xF0997B, 10.4, 3.2, 2.2, 1.6); px(0xD97757, 10.4, 4.6, 2.2, 0.3);
                for (int k = 0; k < 2; k++) { double t = ((f / 2 + k * 9) % 18) / 18.0; px(0xFFFFFF, 10.9 + k * 0.8, 1.2 - t * 1.6, 0.3, 0.3); }
                break;
            case "citrouille": // sa tige et sa feuille, sur le dessus
                px(0x5E7B2E, 5.2, -1.2, 0.6, 1.3); px(0x7FA83A, 5.8, -1.3, 1.6, 0.6); px(0x5E7B2E, 4.4, -0.4, 0.8, 0.3);
                break;
            case "bonhomme": // un haut-de-forme, une écharpe rouge, un nez-carotte et quelques flocons
                px(dark, 1.6, -0.5, 7.8, 0.5); px(dark, 2.8, -2.9, 5.4, 2.4); px(0xE24B4A, 2.8, -1.1, 5.4, 0.4);
                px(0xE24B4A, 1.8, 3.5, 7.4, 0.7); px(0xE24B4A, 7.4, 4.1, 0.9, 1.7); px(0xB23A2A, 7.4, 5.5, 0.9, 0.3);
                px(0xE8822A, 5.0, 2.3, 1.3, 0.45);
                foreach (var v in new[] { new[] { -1.6, 0.0 }, new[] { 12.0, 9.0 }, new[] { -0.8, 17.0 } })
                    px(blue, v[0], -3 + ((f / 3 + v[1]) % 30) / 30.0 * 10, 0.35, 0.35);
                break;
            case "sapin": // la cime et son étoile
            {
                px(0x3F9B4F, 3.4, -0.7, 4.2, 0.8); px(0x3F9B4F, 4.3, -1.5, 2.4, 0.8);
                uint st = f % 30 < 15 ? star : gold;
                px(st, 5.05, -2.3, 0.9, 0.8); px(st, 4.7, -2.0, 1.6, 0.3);
                break;
            }
            case "flocon": // un flocon de neige sur la tête, qui scintille, et une écharpe bleue
            {
                double cx = 5.5, cy = -2.0;
                for (int k = 0; k < 6; k++)
                {
                    double a = Math.PI / 2 + k * Math.PI / 3;
                    for (double s = 0.4; s <= 1.8; s += 0.35) px(blue, cx + Math.Cos(a) * s - 0.18, cy + Math.Sin(a) * s - 0.18, 0.36, 0.36);
                }
                px(0xDDEFF5, cx - 0.4, cy - 0.4, 0.8, 0.8);
                if (f % 60 < 10) { double a = Math.PI / 2 + ((f / 60) % 6) * Math.PI / 3; px(0xFFFFFF, cx + Math.Cos(a) * 1.9 - 0.3, cy + Math.Sin(a) * 1.9 - 0.3, 0.6, 0.6); }
                px(0x378ADD, 1.8, 3.5, 7.4, 0.5);
                break;
            }
        }
    }
}

// ---------- Tu regardes une vidéo ? ----------
static class VideoWatch
{
    static readonly HashSet<string> Browsers = new HashSet<string>(new[] { "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "arc", "opera_gx" }, StringComparer.OrdinalIgnoreCase);
    static readonly string[] TwitchNotChannel = { "browse", "directory", "search", "settings", "following", "subscriptions", "inventory", "wallet", "drops", "messages", "friends", "prime", "store", "login", "sign up" };

    // Une page où l'on regarde quelque chose sur YouTube, Twitch ou Crunchyroll (pas l'accueil ni la recherche)
    public static bool IsVideo(string proc, string title)
    {
        if (string.IsNullOrEmpty(proc)) return false;
        string p = proc.ToLowerInvariant();
        if (p.Contains("crunchyroll") || p.Contains("twitch")) return true; // leurs applis
        if (!Browsers.Contains(p) || string.IsNullOrEmpty(title)) return false;
        string t = System.Text.RegularExpressions.Regex.Replace(title.ToLowerInvariant(), @"^\(\d+\)\s*", "").Trim();
        // Le titre est fait de morceaux « page - site - profil - navigateur »
        var parts = t.Split(new[] { " - ", " — " }, StringSplitOptions.None).Select(x => x.Trim()).ToList();
        int yt = parts.IndexOf("youtube"), tw = parts.IndexOf("twitch"), cr = parts.IndexOf("crunchyroll");
        // YouTube : « Titre - YouTube » (l'accueil s'appelle juste « YouTube », YouTube Music ne compte pas)
        if (yt >= 1) return true;
        // Twitch : « chaîne - Twitch », sauf les pages de navigation
        if (tw >= 1) return !TwitchNotChannel.Any(w => parts[0].StartsWith(w));
        // Crunchyroll : « Watch … » / « Regarder … »
        if (cr >= 1) return parts[0].StartsWith("watch") || parts[0].StartsWith("regard");
        return false;
    }
}

// ---------- Brancher le petit Claude sur Claude Code (les hooks de ~/.claude/settings.json) ----------
static class ClaudeHooks
{
    static readonly string[][] Events = {
        new[] { "UserPromptSubmit", "prompt", null }, new[] { "Stop", "stop", null }, new[] { "Notification", "notification", null },
        new[] { "PreToolUse", "tool", "*" }, new[] { "PostToolUseFailure", "toolfail", "*" } };

    static string File_ { get { return Environment.GetEnvironmentVariable("PETITCLAUDE_CLAUDE_SETTINGS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json"); } }
    static string Exe { get { return Application.ExecutablePath.Replace('\\', '/'); } }

    static Dictionary<string, object> Load()
    {
        if (!File.Exists(File_)) return new Dictionary<string, object>();
        return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(File_, Encoding.UTF8)) ?? new Dictionary<string, object>();
    }

    static bool Ours(object group)
    {
        var d = group as Dictionary<string, object>;
        if (d == null || !d.ContainsKey("hooks")) return false;
        var hooks = d["hooks"] as IEnumerable;
        if (hooks == null) return false;
        foreach (var h in hooks)
        {
            var hd = h as Dictionary<string, object>;
            if (hd == null || !hd.ContainsKey("command") || hd["command"] == null) continue;
            string cmd = hd["command"].ToString();
            if (cmd.IndexOf("PetitClaude", StringComparison.OrdinalIgnoreCase) >= 0 || string.Equals(cmd, Exe, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // Combien des 5 hooks sont branchés sur ce programme-ci
    public static int Status()
    {
        try
        {
            var d = Load();
            var hooks = d.ContainsKey("hooks") ? d["hooks"] as Dictionary<string, object> : null;
            if (hooks == null) return 0;
            int n = 0;
            foreach (var ev in Events)
            {
                var list = hooks.ContainsKey(ev[0]) ? hooks[ev[0]] as IEnumerable : null;
                if (list != null && list.Cast<object>().Any(Ours)) n++;
            }
            return n;
        }
        catch { return 0; }
    }

    // Ajoute (ou met à jour) les 5 hooks, en gardant tous tes autres réglages ; copie de sécurité avant
    public static string Install(bool remove)
    {
        try
        {
            var d = Load();
            if (File.Exists(File_) && !File.Exists(File_ + ".avant-petitclaude")) File.Copy(File_, File_ + ".avant-petitclaude");
            var hooks = d.ContainsKey("hooks") ? d["hooks"] as Dictionary<string, object> : null;
            if (hooks == null) { hooks = new Dictionary<string, object>(); d["hooks"] = hooks; }
            foreach (var ev in Events)
            {
                var list = new ArrayList();
                var old = hooks.ContainsKey(ev[0]) ? hooks[ev[0]] as IEnumerable : null;
                if (old != null) foreach (var gr in old) if (!Ours(gr)) list.Add(gr);
                if (!remove)
                {
                    var hook = new Dictionary<string, object> { { "type", "command" }, { "command", Exe }, { "args", new ArrayList { "--notify", ev[1] } }, { "async", true }, { "timeout", 10 } };
                    var group = new Dictionary<string, object>();
                    if (ev[2] != null) group["matcher"] = ev[2];
                    group["hooks"] = new ArrayList { hook };
                    list.Add(group);
                }
                if (list.Count > 0) hooks[ev[0]] = list; else hooks.Remove(ev[0]);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(File_));
            var sb = new StringBuilder();
            WriteJson(sb, d, 0);
            File.WriteAllText(File_, sb.ToString() + "\n", new UTF8Encoding(false));
            return null;
        }
        catch (Exception ex) { Settings.Log(ex); return ex.Message; }
    }

    // JSON lisible (indenté), pour ne pas abîmer ton fichier de réglages
    static void WriteJson(StringBuilder sb, object v, int depth)
    {
        string pad = new string(' ', (depth + 1) * 2), end = new string(' ', depth * 2);
        if (v == null) sb.Append("null");
        else if (v is string) WriteString(sb, (string)v);
        else if (v is bool) sb.Append((bool)v ? "true" : "false");
        else if (v is int || v is long || v is decimal || v is double || v is float) sb.Append(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture));
        else if (v is IDictionary)
        {
            var dict = (IDictionary)v;
            if (dict.Count == 0) { sb.Append("{}"); return; }
            sb.Append("{\n");
            int i = 0;
            foreach (DictionaryEntry kv in dict)
            {
                sb.Append(pad); WriteString(sb, kv.Key.ToString()); sb.Append(": "); WriteJson(sb, kv.Value, depth + 1);
                sb.Append(++i < dict.Count ? ",\n" : "\n");
            }
            sb.Append(end).Append('}');
        }
        else if (v is IEnumerable)
        {
            var items = ((IEnumerable)v).Cast<object>().ToList();
            if (items.Count == 0) { sb.Append("[]"); return; }
            sb.Append("[\n");
            for (int i = 0; i < items.Count; i++) { sb.Append(pad); WriteJson(sb, items[i], depth + 1); sb.Append(i < items.Count - 1 ? ",\n" : "\n"); }
            sb.Append(end).Append(']');
        }
        else WriteString(sb, v.ToString());
    }

    static void WriteString(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            if (c == '"') sb.Append("\\\"");
            else if (c == '\\') sb.Append("\\\\");
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else if (c == '\t') sb.Append("\\t");
            else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
            else sb.Append(c);
        }
        sb.Append('"');
    }
}

// ---------- Tout ce qui touche le petit Claude lui-même ----------
partial class Pet
{
    Skin skin = Skin.All[0];
    double speed = 1;                                    // Normale, ×1,5, ×2, ×3
    static readonly double[] Speeds = { 1, 1.5, 2, 3 };
    static readonly string[] SpeedNames = { "Normale", "Rapide (×1,5)", "Très rapide (×2)", "Turbo (×3)" };
    bool bouncy, bouncing; int bounces, dizzyTicks, lastBoing; double wallSquash;   // mode balle
    bool hideForVideo = true, streaming, videoNow, ignoreVideo; DateTime videoOffSince = DateTime.MinValue;
    double peekRise, peekBase; int waveTicks;              // sa cachette
    NotifyIcon tray;
    readonly Dictionary<string, string> sessionTools = new Dictionary<string, string>();
    static readonly string[] LinesBounced = { "Wouhou ! Encore !", "J'ai la tête qui tourne…", "Boing boing boing !", "Strike !", "On recommence ?" };

    bool Hiding { get { return st == St.Leave || st == St.Away || st == St.Peek; } }
    bool Lurking { get { return hideForVideo && videoNow && !ignoreVideo && !streaming; } }
    bool WantHidden { get { return streaming || Lurking || DateTime.Now < visitAwayUntil; } } // caché, ou parti en visite

    void LoadMacCfg()
    {
        string v;
        if (cfg.TryGetValue("skin", out v)) skin = Skin.Named(v);
        double d;
        if (cfg.TryGetValue("vitesse", out v) && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) speed = d;
        if (cfg.TryGetValue("balle", out v)) bouncy = v == "1";
        if (cfg.TryGetValue("cacheVideo", out v)) hideForVideo = v != "0";
        InitVisits();
    }

    void SaveMacCfg()
    {
        cfg["skin"] = skin.Id;
        cfg["vitesse"] = speed.ToString(System.Globalization.CultureInfo.InvariantCulture);
        cfg["balle"] = bouncy ? "1" : "0";
        cfg["cacheVideo"] = hideForVideo ? "1" : "0";
        cfg["visites"] = Visits.On ? "1" : "0";
    }

    // ---------- Le menu ----------
    void AddMacMenu(ToolStripItemCollection lui, ToolStripItemCollection reglages)
    {
        var skins = new ToolStripMenuItem("Son skin");
        foreach (var theme in Skin.Themes)
        {
            if (theme.Length > 0) skins.DropDownItems.Add(new ToolStripMenuItem(theme) { Enabled = false });
            foreach (var sk in Skin.All.Where(x => x.Theme == theme))
            {
                var s = sk;
                var it = new ToolStripMenuItem(s.Name, s.Icon(20), (o, e) => SetSkin(s));
                skins.DropDownItems.Add(it);
            }
        }
        skins.DropDownItems.Add(new ToolStripSeparator());
        skins.DropDownItems.Add("Un skin au hasard", null, (o, e) => { var others = Skin.All.Where(x => x != skin).ToList(); SetSkin(others[rnd.Next(others.Count)]); });
        skins.DropDownOpening += (o, e) => { foreach (var it in skins.DropDownItems.OfType<ToolStripMenuItem>()) it.Checked = it.Text == skin.Name; };
        lui.Add(skins);

        var sp = new ToolStripMenuItem("Vitesse");
        for (int i = 0; i < Speeds.Length; i++)
        {
            double v = Speeds[i];
            sp.DropDownItems.Add(new ToolStripMenuItem(SpeedNames[i], null, (o, e) => SetSpeed(v)));
        }
        sp.DropDownOpening += (o, e) => { for (int i = 0; i < Speeds.Length; i++) ((ToolStripMenuItem)sp.DropDownItems[i]).Checked = Math.Abs(Speeds[i] - speed) < 0.01; };
        reglages.Add(sp);
        reglages.Add(Check("Mode balle rebondissante", bouncy, v => { bouncy = v; SaveCfg(); if (v) Say("Lance-moi, je rebondis partout !", 3, null, null); }));
        reglages.Add(Check("Me cacher pendant YouTube, Twitch et Crunchyroll", hideForVideo, v => { hideForVideo = v; SaveCfg(); }));
        reglages.Add(Check("Mode streaming (je reste caché)", streaming, SetStreaming));

        var cc = new ToolStripMenuItem("Claude Code");
        var status = new ToolStripMenuItem("…") { Enabled = false };
        cc.DropDownItems.Add(status);
        cc.DropDownItems.Add("Me brancher sur Claude Code", null, (o, e) =>
        {
            string err = ClaudeHooks.Install(false);
            Say(err == null ? "C'est branché ! Je verrai quand Claude réfléchit, ses outils, et quand il a fini." : "Je n'ai pas pu me brancher : " + err, 6, null, null);
        });
        cc.DropDownItems.Add("Me débrancher de Claude Code", null, (o, e) =>
        {
            string err = ClaudeHooks.Install(true);
            Say(err == null ? "Débranché. Je ne saurai plus quand Claude a fini." : "Je n'ai pas pu me débrancher : " + err, 5, null, null);
        });
        cc.DropDownOpening += (o, e) =>
        {
            int n = ClaudeHooks.Status();
            status.Text = n == 5 ? "Branché (5 signaux sur 5)" : n == 0 ? "Pas encore branché" : "Branché à moitié (" + n + " sur 5)";
        };
        reglages.Add(cc);
        lui.Add(FriendsMenu());
        AddMusiqueMenu(lui, reglages);
    }

    void SetSkin(Skin s)
    {
        ComeDown();
        skin = s;
        SaveCfg();
        if (Hiding) return;
        Say(s.Line, 3, null, null);
        if (OnFloor()) SetState(St.Cheer, 30);
    }

    void SetSpeed(double v)
    {
        bool faster = v > speed;
        speed = v;
        SaveCfg();
        if (Hiding) return;
        Say(v == 1 ? "Je reprends mon rythme." : faster ? Pick(new[] { "Vroum !", "Accrochez-vous !", "Plus vite, plus vite !" }) : "Je ralentis un peu.", 2, null, null);
        Hop();
    }

    // ---------- Le plafond : il grimpe jusqu'en haut, puis avance suspendu, une main après l'autre ----------
    double CeilingY(Rectangle wa) { return wa.Top - 4 * S - skin.HandsRow * S; }
    double HangY(double edge) { return edge - 4 * S - (skin.HandsRow + 0.4) * S; }

    void StepCeiling(Rectangle wa, double minX, double maxX)
    {
        y = CeilingY(wa);
        hangT++;
        if ((frame / 10) % 2 == 0) x += hangDir * S * 0.25 * speed;
        if (x < minX || x > maxX) { x = Math.Max(minX, Math.Min(maxX, x)); hangDir = -hangDir; dir = hangDir; }
        if (--stTicks <= 0) { st = St.Fall; vx = 0; vy = 0; droppedFromHang = true; }
    }

    // ---------- Mode balle ----------
    void StartBouncing()
    {
        bouncing = true;
        bounces = 0;
        perched = false; perchHwnd = IntPtr.Zero; perchInside = false; hangBottom = false;
        st = St.Fall;
    }

    void StepBounce(Rectangle wa, double minX, double maxX, double ground, double g)
    {
        double prevY = y;
        vy += g; x += vx; y += vy;
        double hit = 0;
        // Les bords de l'écran
        if (x < minX) { x = minX; hit = Math.Abs(vx); vx = Math.Abs(vx) * 0.85; wallSquash = Math.Min(1, Math.Abs(vx) / (S * 4.0)); }
        if (x > maxX) { x = maxX; hit = Math.Abs(vx); vx = -Math.Abs(vx) * 0.85; wallSquash = Math.Min(1, Math.Abs(vx) / (S * 4.0)); }
        // Le haut de l'écran : le haut de sa tête le touche
        double roof = wa.Top - 4 * S - skin.TopRow * S;
        if (y < roof) { y = roof; hit = Math.Max(hit, Math.Abs(vy)); vy = Math.Abs(vy) * 0.8; squash = Math.Min(1, Math.Abs(vy) / (S * 6.0)); }
        // Le sol, ou le haut d'une fenêtre (seulement là où il se voit vraiment)
        double floorY = double.NaN; IntPtr floorWin = IntPtr.Zero; Rectangle floorRect = Rectangle.Empty;
        if (vy > 0 && lastWins != null)
        {
            double left = x + Side * S, right = x + (Side + 11) * S;
            foreach (var kv in lastWins)
            {
                var r = kv.Value;
                double py = r.Top - H + 2 * S;
                if (prevY <= py && y >= py && right > r.Left && left < r.Right && r.Top > wa.Top + H
                    && Win.EdgeVisible(kv.Key, left + S, right - S, r.Top + 4)) { floorY = py; floorWin = kv.Key; floorRect = r; break; }
            }
        }
        if (double.IsNaN(floorY) && y >= ground) floorY = ground;
        if (!double.IsNaN(floorY))
        {
            y = floorY;
            double impact = vy;
            if (impact > S * 1.2)
            {
                vy = -impact * 0.78;
                vx *= 0.9;
                hit = Math.Max(hit, impact);
                squash = Math.Min(1, 0.3 + impact / (S * 6.0));
                SpawnDust();
            }
            else
            {
                // Plus assez d'élan : il se pose
                bouncing = false;
                vx = 0; vy = 0;
                if (floorWin != IntPtr.Zero)
                {
                    perchHwnd = floorWin; perched = true; perchInside = false; hangBottom = false;
                    perchOff = x - floorRect.Left;
                    SetState(St.Perch, rnd.Next(200, 500));
                }
                else SetState(St.Idle, 60);
                if (bounces >= 3)
                {
                    dizzyTicks = 120;
                    if (bavard && !BubbleBusy) Say(Pick(LinesBounced), 3, null, null);
                }
                return;
            }
        }
        if (hit > S * 0.3) { bounces++; stats.Add("rebonds"); }
        if (hit > S * 1.8 && frame - lastBoing > 4 && !streaming) { lastBoing = frame; Beeps.Boing(); }
    }

    // ---------- Sa cachette pendant les vidéos, et le mode streaming ----------
    void CheckVideo(DateTime now)
    {
        bool on = VideoWatch.IsVideo(Activity.ForegroundName(), Windows2.Title(Win.GetForegroundWindow()));
        if (on) { videoNow = true; videoOffSince = DateTime.MinValue; }
        else if (videoNow)
        {
            // Il attend un peu avant de revenir, au cas où tu changes d'onglet juste un instant
            if (videoOffSince == DateTime.MinValue) videoOffSince = now;
            if ((now - videoOffSince).TotalSeconds >= 2.5) { videoNow = false; videoOffSince = DateTime.MinValue; ignoreVideo = false; }
        }
        if (WantHidden && !Hiding && !dragging && !working) StartLeaving();
        else if (!WantHidden && Hiding && !(st == St.Peek && stTicks > 0)) ComeBack();
    }

    void SetStreaming(bool on)
    {
        streaming = on;
        if (on) { if (!Hiding && !dragging) StartLeaving(); }
        else if (Hiding && !WantHidden) { ComeBack(); Say("Me revoilà !", 2, null, null); }
    }

    // Il sort de l'écran en marchant, vers le bord le plus proche
    void StartLeaving()
    {
        bouncing = false;
        if (BubbleBusy) bubble.Close();
        perched = false; perchHwnd = IntPtr.Zero; perchInside = false; hangBottom = false;
        Rectangle sc = Screen.FromPoint(new Point((int)x + W / 2, (int)y + H / 2)).Bounds;
        dir = x + W / 2.0 < sc.Left + sc.Width / 2.0 ? -1 : 1;
        vx = 0; vy = 0;
        if (!OnFloor()) y = Ground();
        SetState(St.Leave, 0);
    }

    void StepLeave()
    {
        x += dir * S * 0.75 * speed;
        Rectangle sc = Screen.FromPoint(new Point((int)Math.Max(x, 0), (int)y)).Bounds;
        if (x + W < Screen.AllScreens.Min(s => s.Bounds.Left) || x > Screen.AllScreens.Max(s => s.Bounds.Right) || (dir < 0 && x + W < sc.Left) || (dir > 0 && x > sc.Right)) GoAway();
    }

    void GoAway()
    {
        SetState(St.Away, 0);
        vx = 0; vy = 0; peekRise = 0;
        Hide();
        if (BubbleBusy) bubble.Hide();
        if (streaming) house.Hide();
        ShowTray();
        if (Lurking) Lurk();
    }

    // Il fait le guet dans le coin : seuls le haut de sa tête, ses yeux et ses doigts dépassent
    void Lurk()
    {
        alertTicks = 0; worriedTicks = 0; waveTicks = 0;
        PlacePeek();
        SetState(St.Peek, 0);
        StepPeek();
        ApplyPeek();
    }

    // Claude a fini (ou attend ton accord) pendant qu'il est caché : il monte et te fait coucou
    void PeekUp(bool worriedNow)
    {
        if (st == St.Leave) GoAway();
        PlacePeek();
        if (st != St.Peek) peekRise = 0;
        SetState(St.Peek, 600);   // environ 20 secondes
        alertTicks = 600;
        worriedTicks = worriedNow ? 600 : 0;
        waveTicks = 100;          // un petit coucou de la main
        StepPeek();
        ApplyPeek();
        if (!streaming) { try { System.Media.SystemSounds.Asterisk.Play(); } catch { } }
    }

    void ApplyPeek()
    {
        Location = new Point((int)x, (int)y);
        if (!Visible) Show();
        Win.KeepOnTop(Handle);
        Invalidate();
    }

    // Dans le coin en bas à droite : au-dessus de la barre des tâches, ou en bas de l'écran en plein écran
    void PlacePeek()
    {
        Screen scr = Screen.FromHandle(Win.GetForegroundWindow());
        peekBase = hiddenFs ? scr.Bounds.Bottom : scr.WorkingArea.Bottom;
        x = scr.WorkingArea.Right - W - 3 * S;
    }

    void StepPeek()
    {
        bool up = stTicks > 0;
        if (up) stTicks--;
        if (waveTicks > 0) waveTicks--;
        // Il monte vite, puis redescend : jusqu'au guet pendant une vidéo, sinon il disparaît
        double rest = Lurking ? skin.LurkRise : 0, target = up ? 1 : rest;
        peekRise += (target - peekRise) * (peekRise < target ? 0.16 : 0.2);
        if (!up && rest == 0 && peekRise < 0.03) { SetState(St.Away, 0); Hide(); return; }
        double bob = up && peekRise > 0.9 ? Math.Sin(frame / 9.0) * 0.25 : 0;
        double row = skin.TopRow + (skin.PeekRow - skin.TopRow) * peekRise + bob;
        y = peekBase - 4 * S - row * S;
    }

    // Il revient en marchant depuis un bord
    void ComeBack()
    {
        HideTray();
        peekRise = 0; worriedTicks = 0; alertTicks = 0;
        if (houseOn && !house.Visible && !hiddenFs) house.Show();
        if (st == St.Leave) { dir = -dir; SetState(St.Walk, 120); return; }
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        int from = rnd.Next(2) == 0 ? -1 : 1;
        x = from < 0 ? MinX(wa) : MaxX(wa);
        y = wa.Bottom - H;
        Location = new Point((int)x, (int)y);
        if (!hiddenFs) Show();
        GoTo(wa.Left + wa.Width * (0.3 + 0.4 * rnd.NextDouble()), null);
        if (TellVisitStory()) { }
        else if (!videoNow && !streaming && bavard && rnd.Next(3) == 0) Say(Pick(new[] { "Alors, c'était bien ?", "Fini, l'épisode ?", "Me revoilà !" }), 3, null, null);
    }

    // « Sortir de sa cachette »
    void Reveal()
    {
        streaming = false;
        // Rappelé avant la fin d'une visite : il rentre pour de bon (sinon il se croirait encore parti)
        if (visitingName != null) { visitAwayUntil = DateTime.Now; leaveForVisitAt = DateTime.MinValue; }
        if (videoNow) ignoreVideo = true;
        if (Hiding) { ComeBack(); Say("Coucou, me revoilà !", 2, null, null); }
    }

    // L'icône près de l'horloge (seulement quand il est caché)
    void ShowTray()
    {
        if (tray != null) return;
        var m = new ContextMenuStrip();
        m.Items.Add("Sortir de sa cachette", null, (o, e) => Reveal());
        m.Items.Add(new ToolStripMenuItem("Mode streaming", null, (o, e) => SetStreaming(!streaming)));
        m.Opening += (o, e) => ((ToolStripMenuItem)m.Items[1]).Checked = streaming;
        m.Items.Add("Ouvrir Claude", null, (o, e) => OpenClaude());
        Icon ico;
        using (var img = (Bitmap)skin.Icon(16)) ico = System.Drawing.Icon.FromHandle(img.GetHicon());
        tray = new NotifyIcon { Icon = ico, Text = visitingName != null ? ("Petit Claude est chez " + visitingName).Substring(0, Math.Min(63, ("Petit Claude est chez " + visitingName).Length)) : "Petit Claude est caché", ContextMenuStrip = m, Visible = true };
        tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Reveal(); };
    }

    void HideTray()
    {
        if (tray == null) return;
        tray.Visible = false;
        tray.Dispose();
        tray = null;
    }

    // ---------- Plusieurs sessions de Claude au travail : un petit écran par session ----------
    void CheckMonitors()
    {
        if (thinking.Count >= 2 && (st == St.Idle || st == St.Walk || st == St.Sit) && OnFloor() && !Hiding) SetState(St.Monitor, 90);
    }

    void DrawMonitors(Graphics g, int ox, int gy)
    {
        var tools = thinking.Keys.OrderBy(k => k).Take(4).Select(k => { string t; return sessionTools.TryGetValue(k, out t) ? t : ""; }).ToList();
        var spots = new[] { new[] { -3.9, 3.2, 1 }, new[] { 11.7, 3.2, 1 }, new[] { -3.4, -1.6, 0 }, new[] { 11.2, -1.6, 0 } };
        for (int i = 0; i < tools.Count; i++)
        {
            var p = spots[i];
            Px(g, bHeadset, ox, gy, p[0], p[1], 3.2, 2.5);
            Px(g, bGlass, ox, gy, p[0] + 0.25, p[1] + 0.25, 2.7, 2.0);
            string tool = tools[i];
            using (var color = new SolidBrush(tool == "terminal" ? Color.FromArgb(90, 220, 120) : tool == "marteau" ? Color.FromArgb(217, 119, 87)
                       : tool == "loupe" ? Color.FromArgb(110, 170, 225) : tool == "jumelles" ? Color.FromArgb(170, 120, 230) : Color.FromArgb(150, 150, 160)))
                for (int k = 0; k < 3; k++)
                {
                    double w = 0.6 + ((frame / 7 + k * 2 + i * 3) % 4) * 0.5;
                    Px(g, color, ox, gy, p[0] + 0.45, p[1] + 0.5 + k * 0.55, Math.Min(w, 2.3), 0.3);
                }
            if (p[2] > 0)
            {
                Px(g, bHeadset, ox, gy, p[0] + 1.4, p[1] + 2.5, 0.4, 7.6 - (p[1] + 2.5));
                Px(g, bHeadset, ox, gy, p[0] + 0.6, 7.6, 2.0, 0.4);
            }
        }
    }

    // Des étoiles qui tournent autour de sa tête (après plusieurs rebonds)
    void DrawDizzy(Graphics g, int ox, int oy)
    {
        if (dizzyTicks <= 0) return;
        double cy = skin.TopRow - 0.9;
        for (int i = 0; i < 3; i++)
        {
            double a = frame * 0.16 + i * 2.094, sx = 5.5 + Math.Cos(a) * 4.2, sy = cy + Math.Sin(a) * 0.7;
            Px(g, bAlert, ox, oy, sx - 0.15, sy - 0.55, 0.3, 1.1);
            Px(g, bAlert, ox, oy, sx - 0.55, sy - 0.15, 1.1, 0.3);
        }
    }

    // ---------- Caché : seul le haut de sa tête dépasse, et ses mains s'agrippent au bord ----------
    void DrawPeek(Graphics g)
    {
        int ox = Side * S, oy = 4 * S;
        float edge = (float)(peekBase - y);
        double hand = Math.Min(1, peekRise * 3);
        double look = hover ? lookX : new[] { -0.5, 0, 0.5, 0 }[(frame / 40) % 4];
        var clip = g.Clip;
        g.SetClip(new RectangleF(0, 0, W, Math.Max(0, edge)));
        {
            for (int r = 0; r < BODY.Length; r++)
                for (int c = 0; c < 11; c++)
                    if (BODY[r][c] != '.' && !(r == 3 && (c < 2 || c > 8)) && skin.Outlined) Px(g, Costumes.B(skin.Outline), ox, oy, c - 0.25, r - 0.25, 1.5, 1.5);
            for (int r = 0; r < BODY.Length; r++)
                for (int c = 0; c < 11; c++)
                    if (BODY[r][c] != '.' && !(r == 3 && (c < 2 || c > 8))) Px(g, Costumes.B(skin.Body), ox, oy, c, r, 1, 1);
            Costumes.DrawUnder(g, skin.Id, ox, oy, S, frame, dir);
            foreach (double ec in new[] { 3.0, 7.0 })
            {
                if (blink > 0) Px(g, Costumes.B(skin.Eyes), ox, oy, ec, 2, 1, 1); else Px(g, Costumes.B(skin.Eyes), ox, oy, ec + look, 1, 1, 2);
            }
            if (hover) { Px(g, bBlush, ox, oy, 2.2, 3.2, 0.9, 0.5); Px(g, bBlush, ox, oy, 7.9, 3.2, 0.9, 0.5); }
            Costumes.DrawOver(g, skin.Id, ox, oy, S, frame, look, blink > 0, false); // son costume dépasse aussi du bord
        }
        g.Clip = clip;

        if (hand > 0.05)
        {
            int e = (int)edge;
            var hb = Costumes.B(skin.Body);
            Px(g, hb, ox, e, 0.3, -0.9 * hand, 1.4, 0.9 * hand);
            if (waveTicks > 0 && peekRise > 0.5) Px(g, hb, ox, e, 9.4 + ((frame / 6) % 2) * 0.7, -3.2, 1.1, 3.2); // coucou !
            else Px(g, hb, ox, e, 9.3, -0.9 * hand, 1.4, 0.9 * hand);
        }
        if (alertTicks > 0 && peekRise > 0.85 && (frame / 8) % 2 == 0)
        {
            double pr = skin.PeekRow;
            Px(g, bAlert, ox, oy, 11.3, pr - 3.4, 1, 1.6); Px(g, bAlert, ox, oy, 11.3, pr - 1.4, 1, 0.7);
        }
    }
}
