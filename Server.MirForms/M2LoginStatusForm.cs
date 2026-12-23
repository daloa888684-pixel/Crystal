using Server.MirEnvir;
using Server.MirNetwork;

namespace Server;

internal sealed class M2LoginStatusForm : Form
{
    private readonly Envir world = Envir.Main;
    private readonly Label listener = Value("LoginEndpoint");
    private readonly Label pending = Value("LoginPending");
    private readonly Label selecting = Value("LoginCharacterSelection");
    private readonly Label online = Value("LoginInGame");
    private readonly Label comparing = Value("LoginVersionCheck");
    private readonly Label logins = Value("LoginAllowed");
    private readonly Label registrations = Value("LoginRegistration");
    private readonly Label changingPasswords = Value("LoginChangePassword");
    private readonly Label newCharacters = Value("LoginNewCharacter");
    private readonly Label deletingCharacters = Value("LoginDeleteCharacter");
    private readonly Label enteringGame = Value("LoginEnterGame");
    private readonly Button accountManager = new() { Name = "LoginAccountManager", AutoSize = true, Text = "账号管理" };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };

    public M2LoginStatusForm(Action showAccounts)
    {
        Text = "登录服务";
        var tabs = new TabControl();
        var page = new TabPage("监听和权限");
        tabs.TabPages.Add(page);
        Controls.Add(tabs);
        var settings = new Button { Name = "LoginPermissionSettings", AutoSize = true, Text = "登录与权限设置" };
        settings.Click += (_, _) =>
        {
            using var form = new ConfigForm(ConfigForm.SetupPage.Permissions);
            form.ShowDialog(this);
            UpdateStatus();
        };
        accountManager.Click += (_, _) =>
        {
            showAccounts();
            UpdateStatus();
        };

        M2OptionLayout.ArrangePage(page,
            [
                M2OptionLayout.Group("登录连接", ("游戏监听地址", listener), ("等待登录", pending),
                    ("选择角色", selecting), ("游戏中", online)),
                M2OptionLayout.Group("登录校验", ("客户端版本校验", comparing),
                    ("允许登录", logins), ("允许注册", registrations), ("允许修改密码", changingPasswords))
            ],
            [
                M2OptionLayout.Group("角色与进服", ("创建角色", newCharacters),
                    ("删除角色", deletingCharacters), ("进入游戏", enteringGame)),
                M2OptionLayout.Group("管理入口", (null, settings), (null, accountManager))
            ]);
        M2OptionLayout.ArrangeWindow(this, tabs, new Size(800, 478), new Size(700, 400));

        Shown += (_, _) =>
        {
            UpdateStatus();
            timer.Start();
        };
        timer.Tick += (_, _) => UpdateStatus();
    }

    private void UpdateStatus()
    {
        (string endpoint, _) = world.GetActiveEndpoints();
        listener.Text = endpoint;
        int waiting = 0, choosing = 0, inGame = 0;
        lock (world.Connections)
        {
            foreach (MirConnection connection in world.Connections)
            {
                if (!connection.Connected || connection.Disconnecting) continue;
                switch (connection.Stage)
                {
                    case GameStage.None:
                    case GameStage.Login:
                        waiting++;
                        break;
                    case GameStage.Select:
                        choosing++;
                        break;
                    case GameStage.Game:
                        inGame++;
                        break;
                }
            }
        }
        pending.Text = waiting.ToString();
        selecting.Text = choosing.ToString();
        online.Text = inGame.ToString();
        comparing.Text = Settings.CheckVersion ? "启用" : "关闭";
        logins.Text = State(Settings.AllowLogin);
        registrations.Text = State(Settings.AllowNewAccount);
        changingPasswords.Text = State(Settings.AllowChangePassword);
        newCharacters.Text = State(Settings.AllowNewCharacter);
        deletingCharacters.Text = State(Settings.AllowDeleteCharacter);
        enteringGame.Text = State(Settings.AllowStartGame);
        accountManager.Enabled = world.NetworkListening;
    }

    private static Label Value(string name) => new() { Name = name, Text = "等待采样", AutoSize = true };
    private static string State(bool enabled) => enabled ? "允许" : "关闭";

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
