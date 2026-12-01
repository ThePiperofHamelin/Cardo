using System.Collections.Generic;
using Mirrorhold.Planning;
using UnityEngine;

namespace Mirrorhold.E0
{
    public sealed partial class E0DistrictView
    {
        private Transform _waterLever, _oldFlow, _reliefFlow, _dryFeed, _valveSelection, _outcomeEffects;
        private Transform _workerRoute, _alleyRoute, _signatureMark, _freightPaths, _outletArrow;
        private int _freightRevision = -1;
        public void ShowFreightTraces(bool show)
        {
            if (_freightPaths) _freightPaths.gameObject.SetActive(show);
        }
        private readonly List<Transform> _smoke = new List<Transform>();
        private readonly List<Transform> _damagedPlots = new List<Transform>();
        private RewindEnding _drawnEnding;

        private void RefreshRound(E0Session session, string selected)
        {
            var round = session.Round;
            if (!_waterLever) BuildRoundSurvey(round);
            if (_freightRevision != round.FreightRevision) BuildFreightTraces(round);
            ShowDriverSight(round, session.InspectingDrivers);
            _outletArrow.gameObject.SetActive(round.OldSelected || round.BypassSelected);
            _outletArrow.localRotation = Quaternion.LookRotation(round.OldSelected ? Vector3.left : Vector3.forward);
            var garage = _board.Find(_board.Layout.garage);
            _garageOutline.localPosition = Center(garage.Bounds) + Vector3.up * .35f;
            _waterLever.localRotation = Quaternion.Euler(0, 90 * round.ValveTurns, 0);
            _oldFlow.gameObject.SetActive(round.OldSelected);
            _reliefFlow.gameObject.SetActive(round.BypassSelected && !round.IntakeBlocked);
            _dryFeed.gameObject.SetActive(round.BypassSelected && round.IntakeBlocked);
            _valveSelection.gameObject.SetActive(selected == RewindPlan.JunctionId && session.Underground);
            _workerRoute.gameObject.SetActive(round.SchoolEscape);
            _alleyRoute.gameObject.SetActive(round.CouncilEscape);
            _signatureMark.gameObject.SetActive(round.Signed);
            if (session.Step == TutorialStep.EndingPreview || session.Step == TutorialStep.EndingReview)
            {
                if (_drawnEnding == RewindEnding.Rejected) BuildOutcome(session);
                if (session.Step == TutorialStep.EndingReview) AnimateOutcome(session);
            }
        }

        private void BuildRoundSurvey(RewindPlan round)
        {
            var map = round.Map;
            var sites = round.Sites;
            BuildMarketAwning(round);
            var workers = _board.Find(sites.workers);
            var edge = Center(round.WorkerExit) - Center(workers.Bounds) - Vector3.right * (_unit*.55f);
            var arrow = Box("Pedestrian exit", _plots[workers.Id], edge + Vector3.up*1.75f,
                new Vector3(_unit*.38f,.40f,_unit*.21f), Brass);
            Box("Exit tip", arrow, new Vector3(.48f,.12f,0), new Vector3(.45f,.8f,.65f), Brass);
            DrawTrace("School footpath", _surface, sites.schoolPath, .16f, "#B1AD98", .05f);
            DrawTrace("Council alley", _surface, sites.alley, .17f, "#B1AD98", .05f);
            _workerRoute = DrawTrace("Connected school escape", _surface, sites.schoolPath, .24f, "#789B82", .13f);
            _alleyRoute = DrawTrace("Connected council escape", _surface, sites.alley, .24f, "#789B82", .13f);
            var yard = _board.Find(sites.enclosure).Bounds;
            var wall = Outline("Fixed enclosure walls", _surface, "#867A6A");
            Frame(wall, yard, 1.05f);
            wall.localScale = new Vector3(wall.localScale.x, 6f, wall.localScale.z);
            _signatureMark = Outline("Signed transfer", _surface, Brass);
            Frame(_signatureMark, yard, 2.25f);
            MapText("YARD", _surface, Center(yard) + Vector3.up * 2.35f, .61f);

            _oldFlow = DrawTrace("Historic feed direction", _underground, map.oldChannel, 2.62f, "#E4B289", .085f);
            _reliefFlow = DrawTrace("Relief feed direction", _underground, map.bypass, 2.65f, "#AFDBC0", .11f);
            _dryFeed = Group("Blocked intake", _underground);
            var pos = Center(map.bypassAccess.Cell);
            var cross1 = Box("Closed intake", _dryFeed, pos + Vector3.up*2.7f, new Vector3(.8f,.4f,6), Copper);
            cross1.localRotation = Quaternion.Euler(0,45,0);
            var cross2 = Box("Closed intake", _dryFeed, pos + Vector3.up*2.7f, new Vector3(.8f,.4f,6), Copper);
            cross2.localRotation = Quaternion.Euler(0,-45,0);
            _waterLever = Group("L9 rotatable three-way", _underground);
            _waterLever.localPosition = Center(round.JunctionCell) + Vector3.up * 1.15f;
            DistrictArtwork.PlaceDiverter(_waterLever,Vector3.zero,_unit,14);
            Box("Valve lever", _waterLever, Vector3.left*1.5f + Vector3.up*.8f, new Vector3(4,.6f,.8f), Brass);
            _outletArrow = Group("Selected water outlet",_underground);
            _outletArrow.localPosition = Center(round.JunctionCell) + Vector3.up*3.05f;
            Box("Stem",_outletArrow,Vector3.forward*1.6f,new Vector3(.5f,.2f,2.8f),Brass);
            Box("Tip",_outletArrow,Vector3.forward*3.1f,new Vector3(1.2f,.2f,.8f),Brass);
            _valveSelection = Outline("Selected junction", _underground, Brass);
            Frame(_valveSelection,new RectInt(round.JunctionCell,Vector2Int.one),2.2f);
        }

        private void BuildFreightTraces(RewindPlan round)
        {
            bool wasVisible = _freightPaths && _freightPaths.gameObject.activeSelf;
            if (_freightPaths)
            {
                _freightPaths.gameObject.SetActive(false);
                Destroy(_freightPaths.gameObject);
            }
            _freightRevision = round.FreightRevision;
            _freightPaths = Group("Freight traces to F7",_surface);
            void Draw(Vector2Int[] route, string title, string tint, float offset)
            {
                var sites = System.Array.ConvertAll(route,c => new Site { x = c.x, z = c.y });
                var path = DrawTrace(title,_freightPaths,sites,.55f,tint,.11f);
                path.localPosition = new Vector3(offset,0,offset);
            }
            Draw(round.WarehouseRoute,"Warehouse run","#DEBD79",-.5f);
            Draw(round.FactoryRoute,"Factory run","#87ACB0",.5f);
            _freightPaths.gameObject.SetActive(wasVisible);
        }

        private Transform DrawTrace(string title, Transform parent, Site[] sites, float height, string color, float thickness)
        {
            var group = Group(title, parent);
            for (int i=1; i<sites.Length; i++)
            {
                var a = sites[i-1].Cell;
                var b = sites[i].Cell;
                var step = new Vector2Int(System.Math.Sign(b.x-a.x),System.Math.Sign(b.y-a.y));
                if (a == b || step.x != 0 && step.y != 0)
                    throw new System.ArgumentException(title + " must use adjacent axial runs.");
                while (a != b)
                {
                    var next = a + step;
                    var v = Center(next) - Center(a);
                    var line = Box("Route mark", group, (Center(a)+Center(next))*.5f + Vector3.up*height,
                        new Vector3(_unit*thickness,.14f,v.magnitude*.55f), color);
                    line.localRotation = Quaternion.LookRotation(v);
                    a = next;
                }
            }
            return group;
        }

        public Bounds OutcomeFrame(E0Session session)
        {
            var r = session.Round;
            var ending = session.Submitted.Ending;
            Vector3 focus;
            if (ending == RewindEnding.E1Collision) focus = Center(r.Sites.crossing.Cell);
            else if (ending == RewindEnding.E2Factory) focus = Center(_board.Find(r.Sites.factory).Bounds);
            else if (ending == RewindEnding.UndergroundEcho) focus = Vector3.Lerp(Center(_board.Find(r.Map.garage).Bounds),
                Center(_board.Find("square").Bounds), Mathf.SmoothStep(0,1,session.Elapsed / 3.5f));
            else if (ending == RewindEnding.E3Sacrifice) focus = Center(_board.Find(r.Sites.reserve).Bounds);
            else focus = Center(_board.Find(r.Map.market).Bounds);
            var shot = new Bounds(focus, new Vector3(_unit*4, _unit*.6f, _unit*4));
            if (ending == RewindEnding.E4Safe) shot.Encapsulate(Center(_board.Find("square").Bounds));
            if (ending == RewindEnding.E1Collision)
            {
                float widen = Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.3f,4.5f,session.Elapsed));
                shot.Encapsulate(Vector3.Lerp(focus,Center(_board.Find(r.Sites.factory).Bounds),widen));
                shot.Encapsulate(Vector3.Lerp(focus,Center(_board.Find(r.Map.warehouse).Bounds),widen));
            }
            if (ending == RewindEnding.E3Sacrifice && session.Elapsed > 2f)
                shot.Encapsulate(Vector3.Lerp(focus, Center(_board.Find("council").Bounds), Mathf.Clamp01((session.Elapsed-2f)/2f)));
            if (ending == RewindEnding.E4Safe && session.Elapsed > 2.5f)
                shot.Encapsulate(Vector3.Lerp(focus, Center(_board.Find(r.Sites.factory).Bounds),Mathf.Clamp01((session.Elapsed-2.5f)/1.5f)));
            return shot;
        }

        private void BuildOutcome(E0Session session)
        {
            var round = session.Round;
            _drawnEnding = session.Submitted.Ending;
            _outcomeEffects = Group("Submitted district preview", _surface);
            void Mark(Vector3 center, float start)
            {
                var site = StreetDetail("Scorch and embers",center,start);
                var scorch = Facet("Scorched ground",site,Vector3.up*.70f,new Vector3(_unit*1.6f,.45f,_unit*1.3f),"#544B41");
                scorch.localRotation=Quaternion.Euler(0,21,0);
                for (int i=0;i<3;i++)
                {
                    var ember=Facet("Low flame",site,new Vector3((i-1)*1.3f,1.35f,i%2),new Vector3(1.5f,2.6f,1.3f),
                        i==1 ? "#D6A765" : "#B77850");
                    embers.Add(ember);
                }
                for (int i=0; i<4; i++)
                {
                    var plume = Facet("Smoke",site,new Vector3((i%2-.5f)*2f,2,i/2-.5f),
                        Vector3.one*2f, i%2==0 ? "#746E65" : "#9B9488");
                    _smoke.Add(plume);
                    smokeStarts.Add(start);
                }
            }
            void Damage(string id, float start)
            {
                var plot = _board.Find(id);
                _damagedPlots.Add(_plots[id]);
                Mark(Center(plot.Bounds),start);
            }
            if (_drawnEnding == RewindEnding.E1Collision)
            {
                Mark(Center(round.Sites.crossing.Cell),2.1f);
                Damage(round.Map.warehouse,2.35f);
                Damage(round.Sites.factory,2.65f);
                foreach (var id in new[] {round.Map.market, "school", "council", round.Sites.workers}) Damage(id,3.1f);
            }
            else if (_drawnEnding == RewindEnding.E2Factory) Damage(round.Sites.factory,1.3f);
            else if (_drawnEnding == RewindEnding.E3Sacrifice) Damage(round.Sites.reserve,1.3f);
            else if (_drawnEnding == RewindEnding.UndergroundEcho)
                foreach (var id in new[] {"square", round.Map.garage, round.Sites.workers, "school"}) _damagedPlots.Add(_plots[id]);
            BuildStreetAftermath(session);
        }

        private void AnimateOutcome(E0Session session)
        {
            float t = session.Step == TutorialStep.EndingReview ? E0Session.EndingSeconds : session.Elapsed;
            if (_drawnEnding == RewindEnding.Rejected) return;
            bool collision = _drawnEnding == RewindEnding.E1Collision;
            float beat = collision ? 2.1f : 1.3f;
            if (collision || _drawnEnding == RewindEnding.E4Safe)
            {
                void Arrive(Transform vehicle, Vector2Int[] path, float arrival)
                {
                    if (path.Length < 2) { vehicle.gameObject.SetActive(false); return; }
                    float progress = arrival * (path.Length-1);
                    int i = Mathf.Min((int)progress,path.Length-2);
                    var a = Center(path[i]);
                    var b = Center(path[i+1]);
                    vehicle.position = Vector3.Lerp(a,b,progress-i) + Vector3.up*.3f;
                    vehicle.rotation = Quaternion.LookRotation(b-a);
                }
                float first = Mathf.SmoothStep(0,1,t/beat);
                float second = collision ? first : Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.8f,3.3f,t));
                Arrive(_trafficA,session.Round.WarehouseRoute,first);
                Arrive(_trafficB,session.Round.FactoryRoute,second);
                if (!collision)
                {
                    LeaveCrossing(_trafficA, session.Round.WarehouseRoute, (t-beat)/.85f);
                    LeaveCrossing(_trafficB, session.Round.FactoryRoute, (t-3.3f)/.85f);
                }
                else if(t>beat)
                {
                    float impact=Mathf.SmoothStep(0,1,Mathf.InverseLerp(beat,beat+.3f,t));
                    _trafficA.Rotate(0,18*impact,0,Space.World);
                    _trafficB.Rotate(0,-25*impact,0,Space.World);
                    _trafficB.position += Vector3.right*1.6f*impact;
                }
            }
            _outcomeEffects.gameObject.SetActive(t >= beat);
            AnimateStreetAftermath(session,t);
            float progress = Mathf.SmoothStep(0,1,Mathf.InverseLerp(beat,beat+1.3f,t));
            foreach (Transform plot in _damagedPlots)
                plot.localScale = new Vector3(1,1-.55f*progress,1);
            for (int i=0;i<embers.Count;i++)
            {
                var ember=embers[i];
                float height=1.65f+Mathf.Sin(t*5.5f+i*2)*.48f;
                ember.localScale=new Vector3(1.5f,height,1.25f);
            }
            for (int i=0; i<_smoke.Count; i++)
            {
                var puff = _smoke[i];
                float rise = Mathf.Repeat(Mathf.Max(0,t-smokeStarts[i])*.49f+i*.22f,1f);
                var at = puff.localPosition;
                at.y = 1.4f+rise*_unit*.93f;
                at.x = (i%2-.5f)*1.8f + rise*1.75f;
                puff.localPosition = at;
                puff.localScale = Vector3.one * (1.1f+Mathf.Max(0,rise)*2.6f)*progress;
                puff.localRotation = Quaternion.Euler(18,i*41+t*9,14);
            }
        }
    }
}
