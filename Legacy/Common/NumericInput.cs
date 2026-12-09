using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ServsicPV.Legacy.Common;

public enum NumericInputMode
{
    None,
    Integer,
    Decimal
}

/// <summary>
/// Attached behavior para restringir TextBox a entrada numérica (inteira ou decimal),
/// bloqueando letras, espaços e colagem inválida.
/// </summary>
public static class NumericInput
{
    public static readonly DependencyProperty ModeProperty = DependencyProperty.RegisterAttached(
        "Mode",
        typeof(NumericInputMode),
        typeof(NumericInput),
        new PropertyMetadata(NumericInputMode.None, OnModeChanged));

    public static NumericInputMode GetMode(DependencyObject obj) => (NumericInputMode)obj.GetValue(ModeProperty);
    public static void SetMode(DependencyObject obj, NumericInputMode value) => obj.SetValue(ModeProperty, value);

    private static void OnModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox tb) return;

        tb.PreviewTextInput -= Tb_PreviewTextInput;
        tb.PreviewKeyDown -= Tb_PreviewKeyDown;
        DataObject.RemovePastingHandler(tb, Tb_Pasting);

        if ((NumericInputMode)e.NewValue != NumericInputMode.None)
        {
            tb.PreviewTextInput += Tb_PreviewTextInput;
            tb.PreviewKeyDown += Tb_PreviewKeyDown;
            DataObject.AddPastingHandler(tb, Tb_Pasting);
        }
    }

    private static void Tb_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space)
            e.Handled = true;
    }

    private static void Tb_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not TextBox tb) return;
        var mode = GetMode(tb);
        string textoResultante = SimularTextoResultante(tb, e.Text);
        e.Handled = !TextoEhValido(textoResultante, mode);
    }

    private static void Tb_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (sender is not TextBox tb) return;
        if (!e.DataObject.GetDataPresent(DataFormats.Text))
        {
            e.CancelCommand();
            return;
        }

        string? colado = e.DataObject.GetData(DataFormats.Text) as string;
        if (string.IsNullOrEmpty(colado))
        {
            e.CancelCommand();
            return;
        }

        var mode = GetMode(tb);
        string textoResultante = SimularTextoResultante(tb, colado);
        if (!TextoEhValido(textoResultante, mode))
            e.CancelCommand();
    }

    private static string SimularTextoResultante(TextBox tb, string novoTrecho)
    {
        string atual = tb.Text ?? string.Empty;
        int start = Math.Max(0, Math.Min(tb.SelectionStart, atual.Length));
        int length = Math.Max(0, Math.Min(tb.SelectionLength, atual.Length - start));
        return atual.Remove(start, length).Insert(start, novoTrecho);
    }

    private static bool TextoEhValido(string texto, NumericInputMode mode)
    {
        if (string.IsNullOrEmpty(texto)) return true;

        int separadores = 0;
        foreach (char c in texto)
        {
            if (char.IsDigit(c)) continue;

            if (mode == NumericInputMode.Decimal && (c == ',' || c == '.'))
            {
                separadores++;
                if (separadores <= 1) continue;
            }

            return false;
        }

        return true;
    }
}
