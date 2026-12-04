using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using ServSic.Core.Models;
using Windows.UI;

namespace ServsicPV.Common;

/// <summary>
/// Gerencia o tema visual da aplicação (Modo Claro padrão ServSic e Modo Escuro opcional),
/// persistindo a preferência do usuário localmente e atualizando os pincéis em tempo real.
/// </summary>
public static class ThemeManager
{
    private static readonly string ConfigPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ServsicPV",
        "theme.json");

    private static readonly List<WeakReference<FrameworkElement>> _roots = new();

    public static bool IsDarkMode { get; private set; }

    public static event Action<bool>? ThemeChanged;

    private sealed class ThemeConfig
    {
        public bool IsDarkMode { get; set; }
    }

    public static void Inicializar()
    {
        IsDarkMode = CarregarPreferencia();
        AplicarPinceis(IsDarkMode);
    }

    public static void RegistrarRaiz(FrameworkElement root)
    {
        _roots.RemoveAll(r => !r.TryGetTarget(out _));
        _roots.Add(new WeakReference<FrameworkElement>(root));
        root.RequestedTheme = IsDarkMode ? ElementTheme.Dark : ElementTheme.Light;
    }

    public static void AlternarTema()
    {
        DefinirTema(!IsDarkMode);
    }

    public static void DefinirTema(bool darkMode)
    {
        IsDarkMode = darkMode;
        SalvarPreferencia(darkMode);
        AplicarPinceis(darkMode);

        _roots.RemoveAll(r => !r.TryGetTarget(out _));
        foreach (var weak in _roots)
        {
            if (weak.TryGetTarget(out var root))
            {
                root.RequestedTheme = darkMode ? ElementTheme.Dark : ElementTheme.Light;
            }
        }

        ThemeChanged?.Invoke(darkMode);
    }

    private static void AplicarPinceis(bool dark)
    {
        PedidoVenda.IsDarkTheme = dark;
        Produto.IsDarkTheme = dark;

        if (Application.Current?.Resources == null) return;

        var res = Application.Current.Resources;

        if (dark)
        {
            AtualizarBrush(res, "BrushServsicDark", Color.FromArgb(255, 7, 17, 30));         // #07111E
            AtualizarBrush(res, "BrushServsicNavyLight", Color.FromArgb(255, 30, 41, 59));   // #1E293B
            AtualizarBrush(res, "BrushServsicBlueSoft", Color.FromArgb(255, 12, 74, 110));   // #0C4A6E
            AtualizarBrush(res, "BrushServsicBlueText", Color.FromArgb(255, 255, 255, 255)); // #FFFFFF
            AtualizarBrush(res, "BrushListSelected", Color.FromArgb(255, 30, 41, 59));       // #1E293B
            AtualizarBrush(res, "BrushIceBackground", Color.FromArgb(255, 11, 18, 32));      // #0B1220
            AtualizarBrush(res, "BrushBackgroundIce", Color.FromArgb(255, 11, 18, 32));      // #0B1220
            AtualizarBrush(res, "BrushCardBackground", Color.FromArgb(255, 17, 24, 39));     // #111827
            AtualizarBrush(res, "BrushSurfaceSubtle", Color.FromArgb(255, 30, 41, 59));      // #1E293B
            AtualizarBrush(res, "BrushBorder", Color.FromArgb(255, 51, 65, 85));             // #334155
            AtualizarBrush(res, "BrushTextDark", Color.FromArgb(255, 241, 245, 249));        // #F1F5F9
            AtualizarBrush(res, "BrushTextSubtle", Color.FromArgb(255, 148, 163, 184));      // #94A3B8
            AtualizarBrush(res, "BrushAmberSoft", Color.FromArgb(255, 69, 26, 3));           // #451A03
            AtualizarBrush(res, "BrushAmberText", Color.FromArgb(255, 251, 191, 36));        // #FBBF24
        }
        else
        {
            AtualizarBrush(res, "BrushServsicDark", Color.FromArgb(255, 11, 25, 44));        // #0B192C
            AtualizarBrush(res, "BrushServsicNavyLight", Color.FromArgb(255, 30, 41, 59));   // #1E293B
            AtualizarBrush(res, "BrushServsicBlueSoft", Color.FromArgb(255, 224, 242, 254)); // #E0F2FE
            AtualizarBrush(res, "BrushServsicBlueText", Color.FromArgb(255, 2, 132, 199));   // #0284C7
            AtualizarBrush(res, "BrushListSelected", Color.FromArgb(255, 224, 242, 254));    // #E0F2FE
            AtualizarBrush(res, "BrushIceBackground", Color.FromArgb(255, 248, 250, 252));   // #F8FAFC
            AtualizarBrush(res, "BrushBackgroundIce", Color.FromArgb(255, 248, 250, 252));   // #F8FAFC
            AtualizarBrush(res, "BrushCardBackground", Color.FromArgb(255, 255, 255, 255));  // #FFFFFF
            AtualizarBrush(res, "BrushSurfaceSubtle", Color.FromArgb(255, 241, 245, 249));   // #F1F5F9
            AtualizarBrush(res, "BrushBorder", Color.FromArgb(255, 226, 232, 240));          // #E2E8F0
            AtualizarBrush(res, "BrushTextDark", Color.FromArgb(255, 15, 23, 42));           // #0F172A
            AtualizarBrush(res, "BrushTextSubtle", Color.FromArgb(255, 100, 116, 139));      // #64748B
            AtualizarBrush(res, "BrushAmberSoft", Color.FromArgb(255, 254, 243, 199));       // #FEF3C7
            AtualizarBrush(res, "BrushAmberText", Color.FromArgb(255, 146, 64, 14));         // #92400E
        }
    }

    private static void AtualizarBrush(ResourceDictionary res, string key, Color color)
    {
        if (res.TryGetValue(key, out var obj) && obj is SolidColorBrush brush)
        {
            brush.Color = color;
        }
    }

    private static bool CarregarPreferencia()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<ThemeConfig>(json);
                return cfg?.IsDarkMode ?? false;
            }
        }
        catch { }
        return false;
    }

    private static void SalvarPreferencia(bool dark)
    {
        try
        {
            string? dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(new ThemeConfig { IsDarkMode = dark });
            File.WriteAllText(ConfigPath, json);
        }
        catch { }
    }
}
