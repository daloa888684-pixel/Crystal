namespace Server
{
    public partial class ChangePasswordDialog : Form
    {
        public ChangePasswordDialog()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);

            PasswordTextBox.MaxLength = Globals.MaxPasswordLength;
        }
    }
}
