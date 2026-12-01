using System;
using System.Collections.Generic;
using System.Linq;
using Mirrorhold.BuildingDescriptions;
using UnityEngine;
using UnityEngine.UI;

namespace Mirrorhold.E0
{
    public sealed partial class E0DeskHud
    {
        private enum NotebookSection { Buildings, Streets }
        private RectTransform notebook;
        private Text notebookTitle, notebookBody, notebookVoice, notebookPage;
        private Button streetTab, memoryTab;
        private Text memoryLabel, saveLabel;
        private List<BuildingDescriptionCatalog.Entry> places;
        private IReadOnlyList<StreetMemory> visits;
        private NotebookSection section;
        private int placeIndex, visitIndex, pageIndex;
        private bool deep;
        public bool NotebookOpen => notebook && notebook.gameObject.activeSelf;

        public void BindNotebook(BuildingDescriptionCatalog catalog, Action save, Action load = null)
        {
            places = catalog ? catalog.Entries.Where(e => e != null && e.Key != "Square").ToList() :
                new List<BuildingDescriptionCatalog.Entry>();
            MakeButton(Area("Open notebook", _heading.transform, .43f, .10f, .57f, .90f),
                "Notebook", Muted, Paper, () => { if (NotebookOpen) CloseNotebook(); else OpenNotebook(); }, out _);
            notebook = Area("Architect's notebook", _canvas, .05f, .225f, .71f, .905f);
            Fill(notebook, Paper, true);
            notebookTitle = Caption(Area("Entry title", notebook, .04f, .77f, .95f, .90f), "", 27, Dark);
            notebookBody = Caption(Area("Entry text", notebook, .04f, .40f, .96f, .77f), "", 22, Dark, TextAnchor.UpperLeft);
            notebookVoice = Caption(Area("Pencilled note", notebook, .04f, .19f, .96f, .40f), "", 18, Muted, TextAnchor.UpperLeft);
            MakeButton(Area("Building records", notebook, .03f, .91f, .30f, .985f), "Places", Dark, Paper,
                () => { section = NotebookSection.Buildings; ReadNotebook(); }, out _);
            streetTab = MakeButton(Area("Read street memories", notebook, .31f, .91f, .63f, .985f),
                "Outside the studio", Dark, Paper, () => { section = NotebookSection.Streets; pageIndex = 0; ReadNotebook(); }, out _);
            MakeButton(Area("Close notebook", notebook, .83f, .91f, .97f, .985f), "Close", Dark, Paper, CloseNotebook, out _);
            MakeButton(Area("Previous leaf", notebook, .03f, .025f, .19f, .125f), "Previous", Dark, Paper, () => TurnPage(-1), out _);
            MakeButton(Area("Next leaf", notebook, .20f, .025f, .33f, .125f), "Next", Dark, Paper, () => TurnPage(1), out _);
            memoryTab = MakeButton(Area("Read the other side", notebook, .35f, .025f, load == null ? .61f : .56f, .125f), "Memory", Muted, Paper,
                () => { deep = !deep; ReadNotebook(); }, out memoryLabel);
            if (load != null) MakeButton(Area("Load notebook", notebook, .57f, .025f, .73f, .125f), "Load plan", Dark, Paper, load, out _);
            MakeButton(Area("Save notebook", notebook, load == null ? .67f : .745f, .025f, .97f, .125f), "Save notebook", Dark, Paper, save, out saveLabel);
            notebookPage = Caption(Area("Leaf number", notebook, .04f, .125f, .95f, .19f), "", 15, Muted);
            CloseNotebook();
        }

        public void UpdateNotebook(E0Session session)
        {
            if (!notebook) return;
            visits = session.Memories;
            if (session.InCinema) CloseNotebook();
            if (NotebookOpen) ReadNotebook();
        }

        public void OpenNotebook(string selectedUse = null)
        {
            if (!notebook) return;
            section = NotebookSection.Buildings;
            if (selectedUse == "Square") selectedUse = "Government";
            if (selectedUse == "Playground") selectedUse = "School";
            int selected = places.FindIndex(e => e.Key == selectedUse);
            if (selected >= 0) placeIndex = selected;
            saveLabel.text = "Save notebook";
            notebook.gameObject.SetActive(true);
            notebook.SetAsLastSibling();
            ReadNotebook();
        }

        public void OpenLastStreet()
        {
            if (!notebook || visits == null || visits.Count == 0) return;
            section = NotebookSection.Streets;
            visitIndex = visits.Count - 1;
            pageIndex = 0;
            saveLabel.text = "Save notebook";
            notebook.gameObject.SetActive(true);
            notebook.SetAsLastSibling();
            ReadNotebook();
        }

        public void CloseNotebook() { if (notebook) notebook.gameObject.SetActive(false); }
        public void ShowSaveResult(bool ok) { if (saveLabel) saveLabel.text = ok ? "Notebook saved" : "Save failed"; }

        private void TurnPage(int direction)
        {
            if (section == NotebookSection.Buildings)
            {
                if (places.Count != 0) placeIndex = (placeIndex + direction + places.Count) % places.Count;
            }
            else if (visits != null && visits.Count > 0)
            {
                int count = StreetAftermath.Pages(visits[visitIndex]).Length;
                pageIndex += direction;
                if (pageIndex >= count || pageIndex < 0)
                {
                    visitIndex = (visitIndex + direction + visits.Count) % visits.Count;
                    pageIndex = direction > 0 ? 0 : StreetAftermath.Pages(visits[visitIndex]).Length - 1;
                }
            }
            ReadNotebook();
        }

        private void ReadNotebook()
        {
            bool buildings = section == NotebookSection.Buildings || visits == null || visits.Count == 0;
            streetTab.interactable = visits != null && visits.Count > 0;
            memoryTab.gameObject.SetActive(buildings);
            notebookBody.rectTransform.anchorMin = new Vector2(.04f, buildings ? .40f : .21f);
            notebookVoice.text = "";
            if (buildings && places.Count > 0)
            {
                var entry = places[placeIndex];
                notebookTitle.text = entry.Title;
                notebookBody.text = deep ? entry.Memory : entry.Description;
                string voice = deep ? entry.MemoryVoice : entry.StreetVoice;
                notebookVoice.text = string.IsNullOrEmpty(voice) ? "" : "“" + voice + "”";
                memoryLabel.text = deep ? "Read the street" : "Read the memory";
                notebookPage.text = (deep ? "Memory" : "Street") + "   ·   " + (placeIndex + 1) + " / " + places.Count;
            }
            else if (!buildings)
            {
                var visit = visits[visitIndex];
                var pages = StreetAftermath.Pages(visit);
                notebookTitle.text = StreetAftermath.Title(visit.ending);
                notebookBody.text = pages[pageIndex];
                notebookPage.text = "Outside the studio   ·   " + (pageIndex + 1) + " / " + pages.Length;
            }
        }
    }
}
