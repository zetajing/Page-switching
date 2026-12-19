using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Page_switching;

// 本机账号和角色只管理软件访问；PLC 控制权仍由原有站点协议决定。
internal sealed class LoginService
{
    // 与现有 users.json 保持一致，读取旧账号和创建新账号共用这些参数。
    private const int STORE_VERSION = 1;
    private const int SALT_BYTES = 16;
    private const int HASH_BYTES = 32;
    private const int HASH_ITERATIONS = 600000;

    // 登录窗口和管理页面各自创建服务实例，读写本机账号时必须共用同一把锁。
    private static readonly object AccountLock = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };
    private readonly string _filePath;

    internal LoginService(string? filePath = null)
    {
        _filePath = Path.GetFullPath(filePath ?? ProgramDataPaths.InProgramDirectory("users.json"));
    }

    // 只有文件确实不存在才进入首次注册；损坏或读取失败必须报告错误。
    internal bool HasAccount
    {
        get
        {
            lock (AccountLock)
            {
                return ReadStore() is not null;
            }
        }
    }

    // 空库的第一个账号固定为管理员，已有账号库不允许重新注册覆盖。
    internal LoginUser CreateAccount(string userName, string password)
    {
        lock (AccountLock)
        {
            if (ReadStore() is not null)
            {
                throw new InvalidOperationException("已经创建账号，请登录后由管理员管理账号。");
            }
            userName = ValidateUserName(userName);
            ValidatePassword(password);
            var account = CreateAccountData(userName, password, UserRole.Administrator);
            var store = new AccountStore { Version = STORE_VERSION, Users = new List<AccountData> { account } };
            SaveStore(store, firstAccount: true);
            return new LoginUser(account.UserName, account.Role);
        }
    }

    internal LoginUser? ValidateLogin(string userName, string password)
    {
        lock (AccountLock)
        {
            var store = ReadStore();
            if (store is null || password is null || password.Length is < 8 or > 128)
            {
                return null;
            }
            if (userName is null || userName.Any(char.IsControl))
            {
                return null;
            }
            var account = FindAccount(store, userName.Trim());
            if (account is null)
            {
                return null;
            }

            // 必须使用该账号创建时保存的盐值，才能和文件里的结果比较。
            byte[] salt = Convert.FromBase64String(account.Salt);
            byte[] actual = HashPassword(password, salt);
            byte[] expected = Convert.FromBase64String(account.PasswordHash);
            bool is_match = CryptographicOperations.FixedTimeEquals(actual, expected);
            if (!is_match)
            {
                return null;
            }

            return new LoginUser(account.UserName, account.Role);
        }
    }

    // 只返回账号和角色，不向页面暴露盐值或密码哈希。
    internal IReadOnlyList<LoginUser> GetUsers(LoginUser actor)
    {
        lock (AccountLock)
        {
            var store = RequireAdministrator(actor);
            return store.Users.Select(user => new LoginUser(user.UserName, user.Role)).ToArray();
        }
    }

    internal void AddUser(LoginUser actor, string userName, string password, UserRole role)
    {
        lock (AccountLock)
        {
            var store = RequireAdministrator(actor);
            userName = ValidateUserName(userName);
            ValidatePassword(password);
            if (role is not (UserRole.Administrator or UserRole.Operator))
            {
                throw new ArgumentException("账号角色不正确。", nameof(role));
            }
            if (FindAccount(store, userName) is not null)
            {
                throw new InvalidOperationException("该账号已存在，请使用其他账号名。");
            }
            store.Users.Add(CreateAccountData(userName, password, role));
            SaveStore(store);
        }
    }

    internal void ResetPassword(LoginUser actor, string userName, string password)
    {
        lock (AccountLock)
        {
            var store = RequireAdministrator(actor);
            userName = ValidateUserName(userName);
            ValidatePassword(password);
            var account = FindAccount(store, userName)
                ?? throw new InvalidOperationException("账号不存在。");

            // 重置只更新密码相关字段，保留账号名、角色和列表位置。
            var replacement = CreateAccountData(account.UserName, password, account.Role);
            account.Salt = replacement.Salt;
            account.PasswordHash = replacement.PasswordHash;
            SaveStore(store);
        }
    }

    internal void DeleteUser(LoginUser actor, string userName)
    {
        lock (AccountLock)
        {
            var store = RequireAdministrator(actor);
            userName = ValidateUserName(userName);
            var account = FindAccount(store, userName)
                ?? throw new InvalidOperationException("账号不存在。");

            // 先检查最后一个管理员，再检查是否删除自己，保持原来的提示顺序。
            if (account.Role == UserRole.Administrator)
            {
                int administrator_count = store.Users.Count(user => user.Role == UserRole.Administrator);
                if (administrator_count == 1)
                {
                    throw new InvalidOperationException("不能删除最后一个管理员。");
                }
            }
            if (string.Equals(account.UserName, actor.UserName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("不能删除当前登录账号。");
            }
            store.Users.Remove(account);
            SaveStore(store);
        }
    }

    // 登录、查重和管理操作统一忽略账号名大小写，保留文件里的原始拼写。
    private static AccountData? FindAccount(AccountStore store, string user_name)
    {
        foreach (var account in store.Users)
        {
            if (string.Equals(account.UserName, user_name, StringComparison.OrdinalIgnoreCase))
            {
                return account;
            }
        }

        return null;
    }

    // 管理操作每次重读账号库，不能仅凭调用者携带的角色放行。
    private AccountStore RequireAdministrator(LoginUser actor)
    {
        var store = ReadStore() ?? throw new UnauthorizedAccessException("请先创建管理员账号。");
        var current = actor is null ? null : FindAccount(store, actor.UserName);
        if (current is null || current.Role != UserRole.Administrator)
        {
            throw new UnauthorizedAccessException("只有管理员可以管理账号。");
        }
        return store;
    }

    private AccountStore? ReadStore()
    {
        try
        {
            using var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var store = JsonSerializer.Deserialize<AccountStore>(stream, JsonOptions);
            return ValidateStore(store);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or ArgumentException)
        {
            throw new InvalidDataException("本机账号资料损坏，请恢复账号资料后重试。", ex);
        }
    }

    // 整份账号库通过检查后才允许登录，不能跳过损坏的账号继续保存。
    private static AccountStore ValidateStore(AccountStore? store)
    {
        if (store is null || store.Version != STORE_VERSION || store.Users is null || store.Users.Count == 0)
        {
            throw new InvalidDataException("账号库版本或内容不正确。");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool has_administrator = false;
        foreach (var user in store.Users)
        {
            // Add 返回 false 表示已出现同名账号，包括仅大小写不同的情况。
            if (user is null || ValidateUserName(user.UserName) != user.UserName || !names.Add(user.UserName))
            {
                throw new InvalidDataException("账号记录格式不正确。");
            }

            if (user.Role is not (UserRole.Administrator or UserRole.Operator))
            {
                throw new InvalidDataException("账号记录格式不正确。");
            }

            if (Convert.FromBase64String(user.Salt).Length != SALT_BYTES
                || Convert.FromBase64String(user.PasswordHash).Length != HASH_BYTES)
            {
                throw new InvalidDataException("账号记录格式不正确。");
            }

            if (user.Role == UserRole.Administrator)
            {
                has_administrator = true;
            }
        }

        if (!has_administrator)
        {
            throw new InvalidDataException("账号库缺少管理员。");
        }

        return store;
    }

    // 先完整写入同目录临时文件，再替换旧文件，避免中途退出留下半份账号库。
    private void SaveStore(AccountStore store, bool firstAccount = false)
    {
        string directory = Path.GetDirectoryName(_filePath)!;
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, ".users-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, store, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            if (firstAccount)
            {
                // 其他进程可能刚创建了管理员，首次保存绝不能覆盖它。
                File.Move(temporaryPath, _filePath, overwrite: false);
            }
            else
            {
                File.Replace(temporaryPath, _filePath, destinationBackupFileName: null);
            }
        }
        finally
        {
            // 保存失败也清理临时文件；保留原始异常，便于页面提示真正原因。
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine("清理账号临时文件失败：" + ex);
            }
        }
    }

    private static string ValidateUserName(string userName)
    {
        if (userName is null || userName.Any(char.IsControl))
        {
            throw new ArgumentException("账号请填写 1～32 个字符，不能包含控制字符。");
        }
        userName = userName.Trim();
        if (userName.Length is < 1 or > 32)
        {
            throw new ArgumentException("账号请填写 1～32 个字符。");
        }
        return userName;
    }

    private static void ValidatePassword(string password)
    {
        if (password is null || password.Length is < 8 or > 128)
        {
            throw new ArgumentException("密码请填写 8～128 个字符。");
        }
    }

    private static AccountData CreateAccountData(string userName, string password, UserRole role)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SALT_BYTES);
        return new AccountData
        {
            UserName = userName,
            Role = role,
            Salt = Convert.ToBase64String(salt),
            PasswordHash = Convert.ToBase64String(HashPassword(password, salt))
        };
    }

    // 固定使用 PBKDF2-SHA256；账号库只保存随机盐和哈希。
    private static byte[] HashPassword(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, HASH_ITERATIONS, HashAlgorithmName.SHA256, HASH_BYTES);

    private sealed class AccountStore
    {
        [JsonRequired] public int Version { get; set; }
        [JsonRequired] public List<AccountData> Users { get; set; } = new();
    }

    private sealed class AccountData
    {
        [JsonRequired] public string UserName { get; set; } = string.Empty;
        [JsonRequired] public UserRole Role { get; set; }
        [JsonRequired] public string Salt { get; set; } = string.Empty;
        [JsonRequired] public string PasswordHash { get; set; } = string.Empty;
    }
}
