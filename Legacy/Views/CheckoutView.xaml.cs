using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class CheckoutView : UserControl
{
    public CheckoutView()
    {
        InitializeComponent();
        DataContextChanged += CheckoutView_DataContextChanged;
    }

    private void CheckoutView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is CheckoutViewModel vm)
        {
            vm.OnSolicitarFocoFormaPagamento = FocarFormaPagamento;
            vm.OnSolicitarFocoValor = FocarValor;
            vm.OnSolicitarFocoFinalizar = FocarFinalizar;
        }
    }

    private void FocarComPrioridade(Action acao)
    {
        var priority = IsLoaded ? DispatcherPriority.Input : DispatcherPriority.Loaded;
        Dispatcher.BeginInvoke(priority, acao);
    }

    private void FocarFormaPagamento()
    {
        FocarComPrioridade(() =>
        {
            CmbFormaPagamento.Focus();
            Keyboard.Focus(CmbFormaPagamento);
        });
    }

    private void FocarValor()
    {
        FocarComPrioridade(() =>
        {
            TxtValorInput.Focus();
            Keyboard.Focus(TxtValorInput);
            TxtValorInput.SelectAll();
        });
    }

    private void FocarFinalizar()
    {
        FocarComPrioridade(() =>
        {
            BtnFinalizar.Focus();
            Keyboard.Focus(BtnFinalizar);
        });
    }

    private void CheckoutView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not CheckoutViewModel vm || !vm.IsOpen) return;

        if (e.Key == Key.F6)
        {
            if (vm.FinalizarCheckoutCommand.CanExecute(null))
                vm.FinalizarCheckoutCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelarCheckoutCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void CmbFormaPagamento_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            FocarValor();
            e.Handled = true;
        }
    }

    private void TxtValorInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is CheckoutViewModel vm)
        {
            if (vm.FormaSelecionadaGeraConta)
            {
                FocarComPrioridade(() =>
                {
                    TxtParcelas.Focus();
                    Keyboard.Focus(TxtParcelas);
                    TxtParcelas.SelectAll();
                });
            }
            else if (vm.AdicionarPagamentoCommand.CanExecute(null))
            {
                vm.AdicionarPagamentoCommand.Execute(null);
            }
            e.Handled = true;
        }
    }

    private void TxtParcelas_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is CheckoutViewModel vm && vm.AdicionarPagamentoCommand.CanExecute(null))
        {
            vm.AdicionarPagamentoCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void BtnFinalizar_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is CheckoutViewModel vm && vm.FinalizarCheckoutCommand.CanExecute(null))
        {
            vm.FinalizarCheckoutCommand.Execute(null);
            e.Handled = true;
        }
    }
}
