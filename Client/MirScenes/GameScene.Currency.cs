using System.Globalization;
using System.Text.RegularExpressions;
using System.Drawing;
using Client.MirControls;
using Client.MirScenes.Dialogs;
using S = ServerPackets;

namespace Client.MirScenes
{
    public partial class GameScene
    {
        private static readonly Regex CurrencyMarker = new("\uE000([0-4])\uE001", RegexOptions.Compiled);
        private CurrencyBoard _currencyBoard;
        private S.CurrencyDisplayEntry[] _currencies = Array.Empty<S.CurrencyDisplayEntry>();
        private List<string> _currencySpeech;
        private MirLabel _creditOverlay;

        private void RefreshCreditOverlay()
        {
            if (!DisplayOptions.ShowCreditOverlay)
            {
                if (_creditOverlay != null) _creditOverlay.Visible = false;
                return;
            }

            _creditOverlay ??= new MirLabel { Parent = this, AutoSize = true, ForeColour = Color.Gold, OutLine = true, NotControl = true };
            _creditOverlay.Text = $"{GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.Credit)}：{Credit:N0}";
            _creditOverlay.Location = new Point(
                Math.Min(DisplayOptions.CreditOverlayX, Math.Max(0, Settings.ScreenWidth - _creditOverlay.Size.Width)),
                Math.Min(DisplayOptions.CreditOverlayY, Math.Max(0, Settings.ScreenHeight - _creditOverlay.Size.Height)));
            _creditOverlay.Visible = true;
        }

        /// <summary>布局文件里 {泡点} 这类空用的数，名字以服务端设的为准。没有这种货币返回空。</summary>
        internal string CurrencyText(string name) =>
            Array.Find(_currencies, entry => entry.Name == name)?.Balance.ToString("#,0");

        private void ReceiveCurrencyDisplay(S.CurrencyDisplay packet)
        {
            _currencies = packet.Entries;
            bool first = _currencyBoard == null;
            _currencyBoard ??= new CurrencyBoard(InventoryDialog) { Parent = this };
            LayoutStore.Restore(_currencyBoard);
            _currencyBoard.UpdateCurrencies(_currencies);
            if (first) LayoutStore.Bind(_currencyBoard);
            else LayoutStore.Reapply(_currencyBoard);

            if (_currencySpeech != null && NPCDialog.Visible)
            {
                NPCDialog.BigButtons.Clear();
                NPCDialog.BigButtonDialog.Hide();
                NPCDialog.NewText(RenderCurrencySpeech(_currencySpeech), preservePosition: true);
            }
            RefreshPanelCurrency();
        }

        private List<string> PrepareCurrencySpeech(List<string> lines)
        {
            _currencySpeech = HasCurrency(lines) ? lines : null;
            return _currencySpeech == null ? lines : RenderCurrencySpeech(lines);
        }

        internal static bool HasCurrency(List<string> lines) => lines.Any(line => CurrencyMarker.IsMatch(line));

        internal List<string> RenderCurrencySpeech(List<string> lines)
        {
            return lines.Select(line => CurrencyMarker.Replace(line, match =>
            {
                int slot = match.Groups[1].Value[0] - '0';
                return slot < _currencies.Length
                    ? _currencies[slot].Balance.ToString(CultureInfo.InvariantCulture)
                    : "0";
            })).ToList();
        }
    }
}
