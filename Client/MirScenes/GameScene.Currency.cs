using System.Globalization;
using System.Text.RegularExpressions;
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

        private void ReceiveCurrencyDisplay(S.CurrencyDisplay packet)
        {
            _currencies = packet.Entries;
            _currencyBoard ??= new CurrencyBoard(InventoryDialog) { Parent = this };
            _currencyBoard.UpdateCurrencies(_currencies);

            if (_currencySpeech != null && NPCDialog.Visible)
            {
                NPCDialog.BigButtons.Clear();
                NPCDialog.BigButtonDialog.Hide();
                NPCDialog.NewText(RenderCurrencySpeech(_currencySpeech), preservePosition: true);
            }
        }

        private List<string> PrepareCurrencySpeech(List<string> lines)
        {
            _currencySpeech = lines.Any(line => CurrencyMarker.IsMatch(line)) ? lines : null;
            return _currencySpeech == null ? lines : RenderCurrencySpeech(lines);
        }

        private List<string> RenderCurrencySpeech(List<string> lines)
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
