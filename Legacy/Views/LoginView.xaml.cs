using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ServSic.Core.Models;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class LoginView : Window
{
    public LoginViewModel ViewModel { get; }

    public LoginView()
    {
        InitializeComponent();
        ViewModel = new LoginViewModel();
        DataContext = ViewModel;

        ViewModel.OnLoginSuccess = OnLoginSuccess;
        Loaded += (_, _) =>
        {
            if (ViewModel.SelectedUser != null)
                TxtSenha.Focus();
            else
                CmbUsuarios.Focus();
        };
    }

    private void OnLoginSuccess(Usuario usuario)
    {
        var main = new MainWindow(usuario);
        Application.Current.MainWindow = main;
        main.Show();
        Close();
    }

    private void TxtSenha_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox pb)
            ViewModel.Password = pb.Password;
    }

    private void TxtSenha_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel.LoginCommand.CanExecute(null))
        {
            ViewModel.LoginCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void CmbUsuarios_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            TxtSenha.Focus();
            e.Handled = true;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && ViewModel.IsConfigOpen)
        {
            ViewModel.CloseConfigCommand.Execute(null);
            e.Handled = true;
        }
    }
}
