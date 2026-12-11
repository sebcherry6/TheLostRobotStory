using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using TheLostRobotStory.Core;

namespace TheLostRobotStory.Story
{
    // One step of a quest.
    //   collect : have Count items of type Target
    //   count   : a game event named Target happened Count times ("kill:any", "cache", "win:hack")
    //   flag    : save flag Target is set
    //   talk    : talk to NPC Target
    public class QuestStep
    {
        public string Type { get; set; } = "flag";
        public string Target { get; set; } = "";
        public int Count { get; set; } = 1;
        public string Text { get; set; } = "";

        // where the waypoint points while this step is active: an NPC id, "item:<type>",
        // "interact:<tag>" or empty for no marker
        public string Marker { get; set; } = "";
    }

    public class QuestReward
    {
        public int Scrap { get; set; }
        public int Freed { get; set; }
        public List<string> Actions { get; set; } = new();
    }

    public class QuestDef
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Giver { get; set; } = "";
        public string Description { get; set; } = "";
        public List<QuestStep> Steps { get; set; } = new();
        public QuestReward Reward { get; set; } = new();

        // story event played when the quest is finished
        public string CompleteEvent { get; set; } = "";
    }

    // what an NPC says depends on the first rule whose conditions all hold
    public class TalkRule
    {
        public List<string> When { get; set; } = new();
        public string Event { get; set; } = "";
    }

    public class NpcDef
    {
        public string Name { get; set; } = "";
        public string Color { get; set; } = "#FFC45C";

        // Textures/npc_<sprite>.png, frames as wide as Width
        public string Sprite { get; set; } = "";
        public int Width { get; set; } = 32;
        public int Height { get; set; } = 32;
        public bool Floats { get; set; }

        // only present while these conditions hold (empty = always)
        public List<string> ShowWhen { get; set; } = new();

        public List<TalkRule> Talk { get; set; } = new();
    }

    public class QuestFile
    {
        public Dictionary<string, NpcDef> Npcs { get; set; } = new();
        public List<QuestDef> Quests { get; set; } = new();
    }

    // Loads Content/Story/quests.json and answers questions about quest progress.
    // The state itself lives in SaveData so it saves with everything else.
    public static class QuestBook
    {
        public static Dictionary<string, NpcDef> Npcs { get; private set; } = new();
        public static List<QuestDef> Quests { get; private set; } = new();

        public static void Load()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Content", "Story", "quests.json");

            try
            {
                if (!File.Exists(path))
                {
                    Debug.WriteLine($"[Quests] not found: {path}");
                    return;
                }

                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                };

                QuestFile file = JsonSerializer.Deserialize<QuestFile>(File.ReadAllText(path), options);

                if (file != null)
                {
                    Npcs = file.Npcs ?? new();
                    Quests = file.Quests ?? new();
                }
            }
            catch (Exception ex)
            {
                // a typo in the JSON shouldn't take the game down
                Debug.WriteLine($"[Quests] failed to load: {ex.Message}");
            }
        }

        public static QuestDef Get(string id) => Quests.FirstOrDefault(q => q.Id == id);

        public static NpcDef GetNpc(string id) =>
            id != null && Npcs.TryGetValue(id, out NpcDef npc) ? npc : null;

        // =====================================================
        // CONDITIONS
        //   flag:x  !flag:x  quest:id:none|active|done|ready  quest:id:step:n
        //   item:type:n  freed:n  upgrade:id:n
        // =====================================================

        public static bool Check(IEnumerable<string> conditions, SaveData save)
        {
            if (conditions == null)
                return true;

            foreach (string condition in conditions)
            {
                if (!Check(condition, save))
                    return false;
            }

            return true;
        }

        public static bool Check(string condition, SaveData save)
        {
            if (string.IsNullOrWhiteSpace(condition))
                return true;

            bool negate = condition.StartsWith("!");
            string c = negate ? condition.Substring(1) : condition;
            string[] p = c.Split(':');

            bool result;

            switch (p[0])
            {
                case "flag":
                    result = p.Length > 1 && save.Flags.Contains(string.Join(":", p.Skip(1)));
                    break;

                case "quest":
                    result = p.Length > 2 && CheckQuest(p[1], p[2], p.Length > 3 ? p[3] : null, save);
                    break;

                case "item":
                    result = p.Length > 1 && save.HasItemType(p[1], p.Length > 2 && int.TryParse(p[2], out int n) ? n : 1);
                    break;

                case "freed":
                    result = p.Length > 1 && int.TryParse(p[1], out int f) && save.MachinesFreed >= f;
                    break;

                case "upgrade":
                    result = p.Length > 2 && int.TryParse(p[2], out int u) && save.UpgradeLevel(p[1]) >= u;
                    break;

                default:
                    result = false;
                    break;
            }

            return negate ? !result : result;
        }

        private static bool CheckQuest(string id, string state, string arg, SaveData save)
        {
            save.Quests.TryGetValue(id, out QuestState q);

            switch (state)
            {
                case "none": return q == null;
                case "active": return q != null && q.Status == QuestStatus.Active;
                case "done": return q != null && q.Status == QuestStatus.Done;
                case "started": return q != null;
                case "step": return q != null && q.Status == QuestStatus.Active && int.TryParse(arg, out int s) && q.Step == s;
                default: return false;
            }
        }

        // the event an NPC plays when R-01 talks to it
        public static string TalkEvent(string npcId, SaveData save)
        {
            NpcDef npc = GetNpc(npcId);

            if (npc == null)
                return null;

            foreach (TalkRule rule in npc.Talk)
            {
                if (Check(rule.When, save))
                    return rule.Event;
            }

            return null;
        }
    }

    // Moves quests forward. GameplayScene tells it what happened in the world;
    // it reports back through events so the scene can play sounds and dialogue.
    public class QuestTracker
    {
        private readonly SaveData _save;

        public event Action<QuestDef> Started;
        public event Action<QuestDef> StepCompleted;
        public event Action<QuestDef> Completed;

        public QuestTracker(SaveData save)
        {
            _save = save;
        }

        public IEnumerable<(QuestDef Def, QuestState State)> Active =>
            QuestBook.Quests
                .Where(q => _save.Quests.TryGetValue(q.Id, out QuestState s) && s.Status == QuestStatus.Active)
                .Select(q => (q, _save.Quests[q.Id]));

        public IEnumerable<QuestDef> Finished =>
            QuestBook.Quests.Where(q => _save.Quests.TryGetValue(q.Id, out QuestState s) && s.Status == QuestStatus.Done);

        public bool IsDone(string id) =>
            _save.Quests.TryGetValue(id, out QuestState s) && s.Status == QuestStatus.Done;

        public QuestStep CurrentStep(QuestDef quest)
        {
            if (!_save.Quests.TryGetValue(quest.Id, out QuestState state) || state.Status != QuestStatus.Active)
                return null;

            return state.Step < quest.Steps.Count ? quest.Steps[state.Step] : null;
        }

        public void Start(string id)
        {
            QuestDef quest = QuestBook.Get(id);

            if (quest == null || _save.Quests.ContainsKey(id))
                return;

            _save.Quests[id] = new QuestState { Status = QuestStatus.Active };
            Started?.Invoke(quest);

            // a step may already be done (items picked up before the quest was given)
            Refresh();
        }

        // something countable happened: "kill:any", "kill:Tank", "cache", "win:hack"...
        public void Report(string gameEvent)
        {
            foreach (var (def, state) in Active.ToList())
            {
                QuestStep step = CurrentStep(def);

                if (step == null || step.Type != "count" || !Matches(step.Target, gameEvent))
                    continue;

                state.Count++;

                if (state.Count >= step.Count)
                    Advance(def, state);
            }
        }

        // talking to an NPC finishes "talk" steps aimed at it. Returns true when it did.
        public bool Talk(string npcId)
        {
            bool any = false;

            foreach (var (def, state) in Active.ToList())
            {
                QuestStep step = CurrentStep(def);

                if (step != null && step.Type == "talk" && step.Target == npcId)
                {
                    Advance(def, state);
                    any = true;
                }
            }

            return any;
        }

        // re-check steps that depend on state (items, flags) - call after any change
        public void Refresh()
        {
            bool changed = true;

            // a single refresh can finish several steps in a row
            for (int guard = 0; changed && guard < 16; guard++)
            {
                changed = false;

                foreach (var (def, state) in Active.ToList())
                {
                    QuestStep step = CurrentStep(def);

                    if (step == null)
                        continue;

                    bool done =
                        (step.Type == "collect" && _save.CountItemType(step.Target) >= step.Count) ||
                        (step.Type == "flag" && _save.Flags.Contains(step.Target));

                    if (done)
                    {
                        Advance(def, state);
                        changed = true;
                    }
                }
            }
        }

        // "kill:any" matches every kill, otherwise the names must be equal
        private static bool Matches(string target, string gameEvent)
        {
            if (target == gameEvent)
                return true;

            return target.EndsWith(":any") && gameEvent.StartsWith(target.Substring(0, target.Length - 3));
        }

        private void Advance(QuestDef quest, QuestState state)
        {
            state.Step++;
            state.Count = 0;

            if (state.Step >= quest.Steps.Count)
            {
                state.Status = QuestStatus.Done;
                Completed?.Invoke(quest);
            }
            else
            {
                StepCompleted?.Invoke(quest);
            }
        }

        // text for the journal and HUD: "Find servo coils (1/3)"
        public string StepText(QuestDef quest, QuestStep step, QuestState state)
        {
            switch (step.Type)
            {
                case "collect":
                    return $"{Loc.T(step.Text)} ({Math.Min(_save.CountItemType(step.Target), step.Count)}/{step.Count})";

                case "count":
                    return step.Count > 1 ? $"{Loc.T(step.Text)} ({state.Count}/{step.Count})" : Loc.T(step.Text);

                default:
                    return Loc.T(step.Text);
            }
        }
    }
}
