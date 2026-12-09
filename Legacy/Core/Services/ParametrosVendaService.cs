using System;
using System.IO;
using System.Text.Json;

namespace ServSic.Core.Services;

public class ParametrosVendaConfig
{
    public bool PermitirAlterarPrecoVenda { get; set; } = false;
    public bool PermitirFinalizarVenda { get; set; } = true;
}

/// <summary>
/// Serviço responsável pela persistência dos parâmetros operacionais do SERVSIC PV Legacy.
/// </summary>
public class ParametrosVendaService
{
    private static readonly string ConfigPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ServsicPV",
        "venda_config.json"
    );

    private static ParametrosVendaConfig? _cachedConfig;

    public ParametrosVendaConfig ObterConfiguracao()
    {
        if (_cachedConfig != null) return _cachedConfig;

        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var config = JsonSerializer.Deserialize<ParametrosVendaConfig>(json);
                if (config != null)
                {
                    _cachedConfig = config;
                    return _cachedConfig;
                }
            }
        }
        catch
        {
            // Fallback para padrão se arquivo estiver corrompido
        }

        _cachedConfig = new ParametrosVendaConfig();
        return _cachedConfig;
    }

    public void SalvarConfiguracao(ParametrosVendaConfig config)
    {
        try
        {
            string dir = Path.GetDirectoryName(ConfigPath)!;
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
            _cachedConfig = config;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ParametrosVendaService] Erro ao salvar configuração: {ex.Message}");
        }
    }
}
