using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// i18n 6 bahasa UI penuh (v0.8.12, port bahasa UI iOS): id, en,
/// es, fr, de, ar (RTL). Dua jalur: kunci menu/sidebar (T) dan
/// kamus teks-sumber Indonesia (Tr/ApplyTo, I18nStrings.cs) yang
/// menerjemahkan seluruh pohon visual tanpa restart — teks asli
/// diingat per elemen supaya ganti bahasa bolak-balik bersih.
/// Teks dinamis berinterpolasi (mis. "3 unduhan") tidak diterjemahkan
/// kata-per-kata; label statis di sekitarnya iya.
/// Pilihan tersimpan di MjrSettings.UiLanguage. Arab: FlowDirection
/// root RightToLeft.
/// </summary>
public static class I18n
{
    public static readonly (string Id, string Label)[] Languages =
    {
        ("id", "Bahasa Indonesia"),
        ("en", "English"),
        ("es", "Español"),
        ("fr", "Français"),
        ("de", "Deutsch"),
        ("ar", "العربية"),
    };

    public static string Current
    {
        get
        {
            var lang = MjrSettings.Load().UiLanguage;
            return Dictionaries.ContainsKey(lang) ? lang : "id";
        }
    }

    public static bool IsRtl => Current == "ar";

    public static void SetLanguage(string id)
    {
        var s = MjrSettings.Load();
        s.UiLanguage = Dictionaries.ContainsKey(id) ? id : "id";
        s.Save();
    }

    /// <summary>Terjemahkan kunci; jatuh ke id, lalu ke kunci itu
    /// sendiri bila tidak ada (tidak pernah kosong/crash).</summary>
    public static string T(string key)
    {
        if (Dictionaries.TryGetValue(Current, out var dict)
            && dict.TryGetValue(key, out var text))
            return text;
        if (Dictionaries["id"].TryGetValue(key, out var fallback))
            return fallback;
        return key;
    }

    /// <summary>Terjemahkan teks UI sumber (Indonesia) ke bahasa
    /// aktif; tidak dikenal = teks apa adanya.</summary>
    public static string Tr(string source)
    {
        if (Current == "id") return source;
        return I18nStrings.Source.TryGetValue(source, out var row)
            && row.TryGetValue(Current, out var text) ? text : source;
    }

    private static readonly ConditionalWeakTable<DependencyObject, string>
        Originals = new();

    /// <summary>Terapkan bahasa aktif ke seluruh pohon visual:
    /// TextBlock, ContentControl (Button/CheckBox/TabItem),
    /// MenuItem, HeaderedContentControl, ToolTip teks.</summary>
    public static void ApplyTo(DependencyObject root)
    {
        void SetText(DependencyObject el, string? current,
            Action<string> setter)
        {
            if (current == null) return;
            if (!Originals.TryGetValue(el, out var original))
            {
                original = current;
                Originals.Add(el, original);
            }
            setter(Tr(original));
        }
        void Walk(DependencyObject el)
        {
            switch (el)
            {
                case TextBlock tb:
                    SetText(tb, tb.Text, v => tb.Text = v);
                    break;
                case MenuItem mi:
                    if (mi.Header is string mh)
                        SetText(mi, mh, v => mi.Header = v);
                    foreach (var item in mi.Items)
                        if (item is DependencyObject d) Walk(d);
                    break;
                case HeaderedContentControl hc:
                    if (hc.Header is string hh)
                        SetText(hc, hh, v => hc.Header = v);
                    break;
                case ComboBox:
                    // Item combo (mis. pilihan bahasa) jangan
                    // diterjemahkan: selection box tidak refresh
                    // dan nama bahasa memang tetap (QA v0.8.12).
                    break;
                case ContentControl cc:
                    if (cc.Content is string cs)
                        SetText(cc, cs, v => cc.Content = v);
                    break;
            }
            if (el is FrameworkElement fe && fe.ToolTip is string tip)
                SetText(fe, tip, v => fe.ToolTip = v);
            var count = VisualTreeHelper.GetChildrenCount(el);
            for (var i = 0; i < count; i++)
                Walk(VisualTreeHelper.GetChild(el, i));
            if (el is Panel panel)
                foreach (UIElement child in panel.Children)
                    if (VisualTreeHelper.GetParent(child) == null)
                        Walk(child);
        }
        Walk(root);
    }

    private static readonly Dictionary<string, Dictionary<string, string>>
        Dictionaries = new()
    {
        ["id"] = new()
        {
            ["menu.newTab"] = "Tab baru",
            ["menu.newIncognito"] = "Tab incognito baru",
            ["menu.home"] = "Halaman awal",
            ["menu.bookmark"] = "Simpan ke favorit",
            ["menu.readingList"] = "Daftar bacaan",
            ["menu.print"] = "Cetak…",
            ["menu.autofill"] = "Isi kata sandi",
            ["menu.reader"] = "Mode baca",
            ["menu.translate"] = "Terjemahkan halaman",
            ["menu.find"] = "Cari di halaman",
            ["menu.forensics"] = "Forensik halaman ini",
            ["menu.siteSettings"] = "Pengaturan situs ini (shield)",
            ["menu.bookmarks"] = "Kelola bookmark",
            ["menu.pip"] = "Picture-in-Picture",
            ["menu.privacy"] = "Laporan privasi",
            ["menu.cookies"] = "Cookie situs ini",
            ["menu.clearData"] = "Hapus data…",
            ["menu.downloads"] = "Unduhan",
            ["menu.settings"] = "Pengaturan",
            ["nav.browser"] = "Browser",
            ["nav.downloads"] = "Unduh",
            ["nav.history"] = "Riwayat",
            ["nav.music"] = "Musik",
            ["nav.tools"] = "Tools",
        },
        ["en"] = new()
        {
            ["menu.newTab"] = "New tab",
            ["menu.newIncognito"] = "New incognito tab",
            ["menu.home"] = "Home",
            ["menu.bookmark"] = "Bookmark this page",
            ["menu.readingList"] = "Reading list",
            ["menu.print"] = "Print…",
            ["menu.autofill"] = "Fill password",
            ["menu.reader"] = "Reader mode",
            ["menu.translate"] = "Translate page",
            ["menu.find"] = "Find in page",
            ["menu.forensics"] = "Page forensics",
            ["menu.siteSettings"] = "Site settings (shield)",
            ["menu.bookmarks"] = "Manage bookmarks",
            ["menu.pip"] = "Picture-in-Picture",
            ["menu.privacy"] = "Privacy report",
            ["menu.cookies"] = "Site cookies",
            ["menu.clearData"] = "Clear data…",
            ["menu.downloads"] = "Downloads",
            ["menu.settings"] = "Settings",
            ["nav.browser"] = "Browser",
            ["nav.downloads"] = "Downloads",
            ["nav.history"] = "History",
            ["nav.music"] = "Music",
            ["nav.tools"] = "Tools",
        },
        ["es"] = new()
        {
            ["menu.newTab"] = "Nueva pestaña",
            ["menu.newIncognito"] = "Nueva pestaña de incógnito",
            ["menu.home"] = "Inicio",
            ["menu.bookmark"] = "Guardar en favoritos",
            ["menu.readingList"] = "Lista de lectura",
            ["menu.print"] = "Imprimir…",
            ["menu.autofill"] = "Rellenar contraseña",
            ["menu.reader"] = "Modo lectura",
            ["menu.translate"] = "Traducir página",
            ["menu.find"] = "Buscar en la página",
            ["menu.forensics"] = "Forense de la página",
            ["menu.siteSettings"] = "Ajustes del sitio (shield)",
            ["menu.bookmarks"] = "Gestionar marcadores",
            ["menu.pip"] = "Picture-in-Picture",
            ["menu.privacy"] = "Informe de privacidad",
            ["menu.cookies"] = "Cookies del sitio",
            ["menu.clearData"] = "Borrar datos…",
            ["menu.downloads"] = "Descargas",
            ["menu.settings"] = "Ajustes",
            ["nav.browser"] = "Navegador",
            ["nav.downloads"] = "Descargas",
            ["nav.history"] = "Historial",
            ["nav.music"] = "Música",
            ["nav.tools"] = "Herramientas",
        },
        ["fr"] = new()
        {
            ["menu.newTab"] = "Nouvel onglet",
            ["menu.newIncognito"] = "Nouvel onglet privé",
            ["menu.home"] = "Accueil",
            ["menu.bookmark"] = "Ajouter aux favoris",
            ["menu.readingList"] = "Liste de lecture",
            ["menu.print"] = "Imprimer…",
            ["menu.autofill"] = "Remplir le mot de passe",
            ["menu.reader"] = "Mode lecture",
            ["menu.translate"] = "Traduire la page",
            ["menu.find"] = "Rechercher dans la page",
            ["menu.forensics"] = "Forensique de la page",
            ["menu.siteSettings"] = "Paramètres du site (shield)",
            ["menu.bookmarks"] = "Gérer les favoris",
            ["menu.pip"] = "Picture-in-Picture",
            ["menu.privacy"] = "Rapport de confidentialité",
            ["menu.cookies"] = "Cookies du site",
            ["menu.clearData"] = "Effacer les données…",
            ["menu.downloads"] = "Téléchargements",
            ["menu.settings"] = "Paramètres",
            ["nav.browser"] = "Navigateur",
            ["nav.downloads"] = "Téléchargements",
            ["nav.history"] = "Historique",
            ["nav.music"] = "Musique",
            ["nav.tools"] = "Outils",
        },
        ["de"] = new()
        {
            ["menu.newTab"] = "Neuer Tab",
            ["menu.newIncognito"] = "Neuer Inkognito-Tab",
            ["menu.home"] = "Startseite",
            ["menu.bookmark"] = "Zu Favoriten hinzufügen",
            ["menu.readingList"] = "Leseliste",
            ["menu.print"] = "Drucken…",
            ["menu.autofill"] = "Passwort ausfüllen",
            ["menu.reader"] = "Lesemodus",
            ["menu.translate"] = "Seite übersetzen",
            ["menu.find"] = "Auf Seite suchen",
            ["menu.forensics"] = "Seiten-Forensik",
            ["menu.siteSettings"] = "Website-Einstellungen (Shield)",
            ["menu.bookmarks"] = "Lesezeichen verwalten",
            ["menu.pip"] = "Picture-in-Picture",
            ["menu.privacy"] = "Datenschutzbericht",
            ["menu.cookies"] = "Website-Cookies",
            ["menu.clearData"] = "Daten löschen…",
            ["menu.downloads"] = "Downloads",
            ["menu.settings"] = "Einstellungen",
            ["nav.browser"] = "Browser",
            ["nav.downloads"] = "Downloads",
            ["nav.history"] = "Verlauf",
            ["nav.music"] = "Musik",
            ["nav.tools"] = "Werkzeuge",
        },
        ["ar"] = new()
        {
            ["menu.newTab"] = "علامة تبويب جديدة",
            ["menu.newIncognito"] = "علامة تبويب جديدة للتصفح المتخفي",
            ["menu.home"] = "الصفحة الرئيسية",
            ["menu.bookmark"] = "حفظ في المفضلة",
            ["menu.readingList"] = "قائمة القراءة",
            ["menu.print"] = "طباعة…",
            ["menu.autofill"] = "ملء كلمة المرور",
            ["menu.reader"] = "وضع القراءة",
            ["menu.translate"] = "ترجمة الصفحة",
            ["menu.find"] = "بحث في الصفحة",
            ["menu.forensics"] = "تحليل الصفحة",
            ["menu.siteSettings"] = "إعدادات الموقع (shield)",
            ["menu.bookmarks"] = "إدارة الإشارات",
            ["menu.pip"] = "صورة داخل صورة",
            ["menu.privacy"] = "تقرير الخصوصية",
            ["menu.cookies"] = "ملفات تعريف ارتباط الموقع",
            ["menu.clearData"] = "مسح البيانات…",
            ["menu.downloads"] = "التنزيلات",
            ["menu.settings"] = "الإعدادات",
            ["nav.browser"] = "المتصفح",
            ["nav.downloads"] = "التنزيلات",
            ["nav.history"] = "السجل",
            ["nav.music"] = "الموسيقى",
            ["nav.tools"] = "الأدوات",
        },
    };
}
