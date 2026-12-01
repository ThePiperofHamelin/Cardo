using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Mirrorhold.Planning;
using UnityEngine;

namespace Mirrorhold.E0
{
    [Serializable]
    public sealed class SavedPlot
    {
        public string id;
        public int x, z, turns;
    }

    // Rejected is used only for the first water-main incident in the notebook.
    // A planning application returned for revision never creates a street record.
    [Serializable]
    public sealed class StreetMemory
    {
        public RewindEnding ending;
        public bool west, escape, supplied, oldFeed;
    }

    [Serializable]
    public sealed class DistrictCheckpoint
    {
        public int version = 1;
        public bool intro, previewApproved;
        public string previewMap;
        public int passage;
        public TutorialStep step;
        public MapLayer layer;
        public bool freePlan, firstFreePlan, surveyed, exchanged, askedDrivers, inspecting, driverQuestion;
        public bool hasIncident, signed;
        public int incidentX, incidentZ, valve, goal, award, zoom;
        public string selected;
        public float elapsed;
        public SavedPlot[] plots;
        public StreetMemory[] memories;
    }

    public sealed partial class E0Session
    {
        private readonly List<StreetMemory> memories = new List<StreetMemory>();
        public IReadOnlyList<StreetMemory> Memories => memories;

        public void RetainNotebook(E0Session prior)
        {
            if (prior != null) memories.AddRange(prior.memories);
        }

        private void RememberStreet()
        {
            var entry = new StreetMemory {
                ending = Round == null ? RewindEnding.Rejected : Submitted.Ending,
                west = Submitted.WestDock, escape = Submitted.EscapeRoute, supplied = Submitted.WaterSupply,
                oldFeed = Round != null && Round.OldSelected
            };
            memories.RemoveAll(m => m.ending == entry.ending);
            memories.Add(entry);
        }

        public DistrictCheckpoint Capture()
        {
            var cell = IncidentCell.GetValueOrDefault();
            return new DistrictCheckpoint {
                step = Step, layer = Layer, elapsed = Elapsed, freePlan = Round != null, firstFreePlan = FirstFreePlan,
                surveyed = LayerLessonComplete, exchanged = _exchanged, goal = (int)_rotationGoal, award = (int)RotationAward,
                hasIncident = IncidentCell.HasValue, incidentX = cell.x, incidentZ = cell.y,
                valve = Round?.ValveTurns ?? 0, signed = Round != null && Round.Signed,
                askedDrivers = _askedDriverQuestion, inspecting = InspectingDrivers, driverQuestion = ShowDriverQuestion,
                plots = Board.CapturePlots(),
                memories = memories.ToArray()
            };
        }

        public static bool TryRestore(DistrictCheckpoint saved, E0Layout initial, ApprovalProfile initialProfile,
            E0Layout rewind, ApprovalProfile rewindProfile, out E0Session session)
        {
            session = null;
            if (saved == null || saved.intro || !string.IsNullOrEmpty(saved.previewMap) || saved.version != 1 || !Enum.IsDefined(typeof(TutorialStep), saved.step) ||
                !Enum.IsDefined(typeof(MapLayer), saved.layer) || float.IsNaN(saved.elapsed) || float.IsInfinity(saved.elapsed) ||
                saved.elapsed < 0 || saved.freePlan != (saved.step >= TutorialStep.Replanning) ||
                saved.memories == null || saved.memories.Length > Enum.GetValues(typeof(RewindEnding)).Length ||
                saved.memories.Any(m => m == null || !Enum.IsDefined(typeof(RewindEnding), m.ending)) ||
                saved.memories.Select(m => m.ending).Distinct().Count() != saved.memories.Length) return false;
            if (saved.step < TutorialStep.Incident && saved.layer != MapLayer.Outer ||
                saved.step >= TutorialStep.EndingPreview && saved.layer != MapLayer.Outer ||
                saved.inspecting && (!saved.firstFreePlan || saved.step != TutorialStep.Replanning || saved.layer == MapLayer.Inner)) return false;
            var restored = new E0Session(initial, initialProfile);
            if (saved.freePlan)
            {
                if (rewind == null || !rewindProfile || saved.hasIncident) return false;
                restored.Round = new RewindPlan(rewind);
                restored.Board = restored.Round.Board;
                restored.Profile = rewindProfile;
            }
            if (!restored.Board.RestorePlots(saved.plots)) return false;
            if (restored.Round != null && !restored.Round.RestoreOperations(saved.valve, saved.signed)) return false;
            if (saved.hasIncident)
            {
                var cell = new Vector2Int(saved.incidentX, saved.incidentZ);
                if (!restored.Board.IsDamaged(cell) || (saved.step != TutorialStep.Incident && saved.step != TutorialStep.Review)) return false;
                restored.IncidentCell = cell;
            }
            restored._exchanged = saved.exchanged;
            restored._rotationGoal = (ApprovalCriterion)saved.goal;
            restored.RotationAward = (ApprovalCriterion)saved.award;
            restored._askedDriverQuestion = saved.askedDrivers;
            restored.InspectingDrivers = saved.inspecting;
            restored.ShowDriverQuestion = saved.inspecting && saved.driverQuestion;
            restored.LayerLessonComplete = saved.surveyed;
            restored.FirstFreePlan = saved.firstFreePlan;
            restored.Layer = saved.layer;
            restored.Step = saved.step;
            restored.Elapsed = saved.elapsed;
            restored.memories.AddRange(saved.memories);
            if (saved.step >= TutorialStep.EndingPreview)
            {
                restored.Submitted = restored.Round.Assessment;
                if (restored.Submitted.Ending == RewindEnding.Rejected) return false;
            }
            session = restored;
            return true;
        }
    }

    public sealed class DistrictSaveStore
    {
        [Serializable] private sealed class Envelope { public string payload, digest; }
        private readonly string path;
        private bool recovered;
        public DistrictSaveStore(string directory) { path = Path.Combine(directory, "notebook.json"); }
        public static bool ResumeRequested { get; set; }

        public static DistrictSaveStore Open(bool preview = false)
        {
            string directory = Environment.GetEnvironmentVariable("MIRRORHOLD_SAVE_DIRECTORY");
            if (string.IsNullOrWhiteSpace(directory)) directory = Path.Combine(Application.persistentDataPath, Application.isEditor ? "Mirrorhold-Editor" : "Mirrorhold");
            return new DistrictSaveStore(preview ? Path.Combine(directory, "E1-preview") : directory);
        }

        private static string Digest(string text)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }

        private static DistrictCheckpoint Read(string file)
        {
            try
            {
                var info = new FileInfo(file);
                if (!info.Exists || info.Length > 1024 * 1024) return null;
                var packet = JsonUtility.FromJson<Envelope>(File.ReadAllText(file));
                if (string.IsNullOrEmpty(packet?.payload) || Digest(packet.payload) != packet.digest) return null;
                var data = JsonUtility.FromJson<DistrictCheckpoint>(packet.payload);
                return data?.version == 1 && (data.intro ? data.passage >= 0 : data.plots != null && data.plots.Length > 0) ? data : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return null; }
        }

        public bool TryRead(Func<DistrictCheckpoint, bool> accept)
        {
            var current = Read(path);
            if (current != null && accept(current)) { recovered = false; return true; }
            var backup = Read(path + ".bak");
            recovered = backup != null && accept(backup);
            return recovered;
        }

        public bool Save(DistrictCheckpoint snapshot, out string error)
        {
            error = null;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string payload = JsonUtility.ToJson(snapshot);
                byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Envelope { payload = payload, digest = Digest(payload) }));
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(temp, path, recovered || Read(path) == null ? null : path + ".bak");
                else File.Move(temp, path);
                recovered = false;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                error = "The notebook could not be saved. " + e.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
