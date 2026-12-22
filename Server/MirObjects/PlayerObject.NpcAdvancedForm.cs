using System.Text.RegularExpressions;
using C = ClientPackets;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        private const string NpcFormValues = "NPCAdvancedFormValues";
        private static readonly Regex NpcFormVariable = new(@"<\$(?<prefix>INPUT|BOX|BOXID)_(?<id>[A-Za-z][A-Za-z0-9_]{0,19})>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private sealed record AdvancedForm(uint Version, uint NpcId, int ScriptId,
            Dictionary<string, int> Fields, HashSet<string> Slots, HashSet<string> Pages);

        private AdvancedForm _advancedNpcForm;
        private uint _advancedNpcVersion;

        internal void SendNpcFormPage(S.NPCResponse response)
        {
            _advancedNpcForm = null;
            if (response.Page == null) return;

            var widgets = new List<NpcLayoutTag>();
            var controls = new List<NpcLayoutTag>();
            foreach (string line in response.Page)
            {
                if (NpcAdvancedLayout.HasWidgets(line)) NpcAdvancedLayout.ExtractWidgets(line, widgets);
                if (NpcLayout.HasTag(line)) NpcLayout.Extract(line, controls);
            }

            var fields = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var slots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var widget in widgets)
            {
                string id = widget.Get("id");
                if (!NpcAdvancedLayout.ValidId(id)) continue;
                if (widget.Type == "INPUTTEXT" && fields.Count < NpcAdvancedLayout.MaxFields)
                    fields.TryAdd(id, Math.Clamp(widget.GetInt("max", 40), 1, NpcAdvancedLayout.MaxInputLength));
                else if (widget.Type == "ITEMBOX" && slots.Count < NpcAdvancedLayout.MaxItems) slots.Add(id);
            }
            foreach (var control in controls)
            {
                if (control.Type != "BUTTON" || !control.GetBool("submit") || control.Link == null ||
                    !control.Link.StartsWith('@') || control.Link.Length > 28) continue;
                pages.Add($"[{control.Link}]");
            }

            if (fields.Count + slots.Count > 0 && pages.Count > 0)
            {
                if (++_advancedNpcVersion == 0) _advancedNpcVersion++;
                _advancedNpcForm = new AdvancedForm(_advancedNpcVersion, NPCObjectID, NPCScriptID, fields, slots, pages);
                if (Connection.SupportsNpcAdvancedLayout) response.FormVersion = _advancedNpcVersion;
            }

            if (!Connection.SupportsNpcAdvancedLayout && widgets.Count != 0)
                response.Page = response.Page.Select(line => NpcAdvancedLayout.ExtractWidgets(line, new()))
                    .Where(line => !string.IsNullOrWhiteSpace(line)).ToList();
        }

        internal bool RequiresNpcForm(uint npc, int script, string page) =>
            _advancedNpcForm is { } form && form.NpcId == npc && form.ScriptId == script && form.Pages.Contains(page);

        internal void SubmitNpcForm(C.NpcAdvancedSubmit submission)
        {
            var form = _advancedNpcForm;
            if (!submission.Valid || form == null || Dead ||
                form.Version != submission.FormVersion || form.NpcId != submission.NPCID ||
                form.NpcId != NPCObjectID || form.ScriptId != NPCScriptID || !form.Pages.Contains(submission.Page) ||
                form.Fields.Count != submission.Variables.Count || form.Slots.Count != submission.Items.Count) return;

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in submission.Variables)
            {
                if (!form.Fields.TryGetValue(field.Key, out int max) || field.Value.Length > max ||
                    !values.TryAdd("INPUT_" + field.Key, CleanInput(field.Value))) return;
            }
            var ids = new HashSet<ulong>();
            foreach (var slot in submission.Items)
            {
                if (!form.Slots.Contains(slot.Key)) return;
                string name = "";
                if (slot.Value != 0)
                {
                    var item = Info.Inventory.FirstOrDefault(current => current?.UniqueID == slot.Value);
                    if (item == null || !ids.Add(slot.Value)) return;
                    name = item.Info.Name;
                }
                if (!values.TryAdd("BOX_" + slot.Key, CleanInput(name))) return;
                values["BOXID_" + slot.Key] = slot.Value.ToString();
            }

            _advancedNpcForm = null;
            NPCData[NpcFormValues] = values;
            try
            {
                if (form.NpcId == Envir.DefaultNPC.LoadedObjectID) CallDefaultNPC(submission.Page);
                else CallNPC(form.NpcId, submission.Page);
            }
            finally
            {
                NPCData.Remove(NpcFormValues);
            }
        }

        internal string ReplaceNpcFormValues(string value)
        {
            if (!NPCData.TryGetValue(NpcFormValues, out object data) ||
                data is not Dictionary<string, string> values) return value;
            return NpcFormVariable.Replace(value, match => values.GetValueOrDefault(
                match.Groups["prefix"].Value + "_" + match.Groups["id"].Value, ""));
        }

        private static string CleanInput(string value) => new(value.Select(character => character switch
        {
            '<' => '＜', '>' => '＞', '|' => '｜', '\\' => '＼', '{' => '｛', '}' => '｝',
            _ when char.IsControl(character) => ' ',
            _ => character
        }).ToArray());
    }
}
