using System.ComponentModel;

namespace Page_switching.panel;

public partial class AccountManagementPage : UserControl
{
    // 下拉框按 Designer 中的顺序排列，不能把索引直接转换为 UserRole。
    private const int OPERATOR_INDEX = 0;
    private const int ADMINISTRATOR_INDEX = 1;

    private readonly LoginService _loginService;
    private readonly LoginUser? _currentUser;
    private bool _busy;

    public AccountManagementPage() : this(new LoginService(), null) { }

    internal AccountManagementPage(LoginService loginService, LoginUser? currentUser)
    {
        _loginService = loginService;
        _currentUser = currentUser;
        InitializeComponent();
        roleComboBox.SelectedIndex = OPERATOR_INDEX;
    }

    // 每次回到账号页重新读取列表；隐藏时清除密码，不在页面缓存中保留明文。
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
        {
            passwordInput.Clear();
            confirmPasswordInput.Clear();
            return;
        }

        bool is_designer = LicenseManager.UsageMode == LicenseUsageMode.Designtime;
        if (is_designer || DesignMode || _busy)
        {
            return;
        }

        try
        {
            ReloadUsers();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            messageLabel.Text = ex.Message;
            addButton.Enabled = false;
            resetButton.Enabled = false;
            deleteButton.Enabled = false;
        }
    }

    private void ReloadUsers()
    {
        if (_currentUser is null || !_currentUser.IsAdministrator)
        {
            throw new UnauthorizedAccessException("仅管理员可以管理账号。");
        }
        var users = _loginService.GetUsers(_currentUser);
        accountGrid.Rows.Clear();
        foreach (var user in users)
        {
            accountGrid.Rows.Add(user.UserName, user.RoleText);
        }

        accountGrid.ClearSelection();
        addButton.Enabled = !_busy;
        UpdateSelection();
    }

    private string? SelectedUserName
    {
        get
        {
            if (accountGrid.SelectedRows.Count == 0)
            {
                return null;
            }

            DataGridViewRow row = accountGrid.SelectedRows[0];
            return row.Cells[0].Value?.ToString();
        }
    }

    private void AccountGrid_SelectionChanged(object? sender, EventArgs e) => UpdateSelection();

    private void UpdateSelection()
    {
        string? selected = SelectedUserName;
        selectedAccountLabel.Text = selected is null ? "左侧选择账号可重置密码或删除。" : "当前选择：" + selected;

        // 允许重置自己的密码，但不能删除当前登录账号。服务还会检查最后一个管理员。
        bool can_edit = !_busy && selected is not null;
        bool is_current_user = string.Equals(selected, _currentUser?.UserName, StringComparison.OrdinalIgnoreCase);
        resetButton.Enabled = can_edit;
        deleteButton.Enabled = can_edit && !is_current_user;
    }

    private async void AddButton_Click(object? sender, EventArgs e)
    {
        if (!ValidatePassword())
        {
            return;
        }
        string name = userNameInput.Text.Trim();
        string password = passwordInput.Text;
        UserRole role = roleComboBox.SelectedIndex == ADMINISTRATOR_INDEX
            ? UserRole.Administrator
            : UserRole.Operator;

        if (!TryBeginAccountChange()) return;
        try
        {
            await Task.Run(() => _loginService.AddUser(_currentUser!, name, password, role));
            RefreshAfterAccountChange("新增账号：" + name);
        }
        catch (Exception ex) when (IsAccountError(ex))
        {
            ReportAccountError(ex);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async void ResetButton_Click(object? sender, EventArgs e)
    {
        string? name = SelectedUserName;
        if (name is null || !ValidatePassword())
        {
            return;
        }
        string password = passwordInput.Text;

        if (!TryBeginAccountChange()) return;
        try
        {
            await Task.Run(() => _loginService.ResetPassword(_currentUser!, name, password));
            RefreshAfterAccountChange("已重置密码：" + name);
        }
        catch (Exception ex) when (IsAccountError(ex))
        {
            ReportAccountError(ex);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async void DeleteButton_Click(object? sender, EventArgs e)
    {
        string? name = SelectedUserName;
        if (name is null)
        {
            return;
        }

        DialogResult answer = MessageBox.Show(this, "确定删除账号“" + name + "”？", "删除账号",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        if (!TryBeginAccountChange()) return;
        try
        {
            await Task.Run(() => _loginService.DeleteUser(_currentUser!, name));
            RefreshAfterAccountChange("删除账号：" + name);
        }
        catch (Exception ex) when (IsAccountError(ex))
        {
            ReportAccountError(ex);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private bool ValidatePassword()
    {
        if (passwordInput.Text.Length is < 8 or > 128)
        {
            messageLabel.Text = "密码请填写 8～128 个字符。";
            return false;
        }
        if (passwordInput.Text != confirmPasswordInput.Text)
        {
            messageLabel.Text = "两次输入的密码不一致。";
            return false;
        }
        return true;
    }

    // 仅管理员可以提交，一次只允许执行一个账号操作。服务仍会再次校验权限。
    private bool TryBeginAccountChange()
    {
        if (_busy || _currentUser?.IsAdministrator != true) return false;

        SetBusy(true);
        return true;
    }

    private void RefreshAfterAccountChange(string message)
    {
        if (IsDisposed || Disposing) return;

        passwordInput.Clear();
        confirmPasswordInput.Clear();
        ReloadUsers();
        messageLabel.Text = message;
        OperationJournal.Record("账号管理", _currentUser!.UserName + "：" + message);
    }

    private static bool IsAccountError(Exception ex)
    {
        return ex is ArgumentException or InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException;
    }

    private void ReportAccountError(Exception ex)
    {
        if (!IsDisposed && !Disposing)
        {
            messageLabel.Text = ex.Message;
        }
        OperationJournal.Record("账号管理", "操作失败：" + ex.Message);
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        accountGrid.Enabled = !busy;
        userNameInput.Enabled = !busy;
        roleComboBox.Enabled = !busy;
        passwordInput.Enabled = !busy;
        confirmPasswordInput.Enabled = !busy;
        addButton.Enabled = !busy;
        closeButton.Enabled = !busy;
        if (busy)
        {
            messageLabel.Text = "正在保存，请稍候…";
        }
        UpdateSelection();
    }

    internal event EventHandler? BackRequested;

    // 返回也由主窗体切页；账号写入期间等待这次提交完成。
    private void CloseButton_Click(object? sender, EventArgs e)
    {
        if (!_busy)
        {
            BackRequested?.Invoke(this, e);
        }
    }
}
