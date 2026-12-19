namespace Page_switching;

// 软件账号角色与 PLC 控制权分别管理，管理员也必须经过 PLC 授权才能操作设备。
internal enum UserRole
{
    // users.json 保存的是数字。这里的编号与页面下拉框的排列顺序不同。
    Administrator = 0,
    Operator = 1
}

// 登录后页面只需要账号名和软件角色，密码校验信息留在账号服务内。
internal sealed record LoginUser(string UserName, UserRole Role)
{
    internal bool IsAdministrator => Role == UserRole.Administrator;
    internal string RoleText => IsAdministrator ? "管理员" : "操作员";
}
