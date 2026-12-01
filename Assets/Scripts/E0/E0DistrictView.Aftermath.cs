using System.Collections.Generic;
using UnityEngine;

namespace Mirrorhold.E0
{
    public sealed partial class E0DistrictView
    {
        private readonly List<Transform> streetDetails = new List<Transform>();
        private readonly List<float> revealAt = new List<float>();
        private Transform statue, walkingChild, clockHand;
        private Vector3 childStart;

        private Mesh reliefMesh;
        private readonly List<Transform> embers = new List<Transform>();
        private readonly List<float> smokeStarts = new List<float>();

        private Transform Facet(string label, Transform parent, Vector3 position, Vector3 scale, string color)
        {
            if (!reliefMesh)
            {
                const int sides = 9;
                var points = new Vector3[sides + 2];
                points[sides] = new Vector3(-.08f,.62f,.06f);
                points[sides+1] = new Vector3(.04f,-.48f,-.06f);
                var faces = new int[sides*6];
                for (int i=0; i<sides; i++)
                {
                    float a=i*2*Mathf.PI/sides;
                    float radius=i%3==0 ? .52f : .44f;
                    points[i]=new Vector3(Mathf.Cos(a)*radius, .06f*Mathf.Sin(i*2.1f), Mathf.Sin(a)*radius);
                    int next=(i+1)%sides;
                    int k=i*6;
                    faces[k]=sides; faces[k+1]=next; faces[k+2]=i;
                    faces[k+3]=sides+1; faces[k+4]=i; faces[k+5]=next;
                }
                reliefMesh = new Mesh { name = "District street fragments" };
                reliefMesh.vertices=points;
                reliefMesh.triangles=faces;
                reliefMesh.RecalculateNormals();
                reliefMesh.RecalculateBounds();
            }
            var piece=Group(label,parent);
            piece.localPosition=position;
            piece.localScale=scale;
            piece.gameObject.AddComponent<MeshFilter>().sharedMesh=reliefMesh;
            piece.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Tint(color);
            return piece;
        }

        private Transform StreetDetail(string name, Vector3 at, float start)
        {
            var detail = Group(name, _outcomeEffects);
            detail.localPosition = at;
            streetDetails.Add(detail);
            revealAt.Add(start);
            return detail;
        }

        private Transform StreetStatue(Transform parent)
        {
            var bronze = Group("Undying Spark", parent);
            Box("Plinth", bronze, Vector3.up * .8f, new Vector3(3.2f, 1.6f, 2.8f), "#817C70");
            Box("Coat", bronze, Vector3.up * 3, new Vector3(1.2f, 3, 1), "#546F64");
            Box("Head", bronze, Vector3.up * 5, Vector3.one, "#637D6C");
            Box("Raised torch", bronze, new Vector3(.8f, 5, 0), new Vector3(.45f, 2, .45f), "#788C75");
            return bronze;
        }

        private Transform Figure(Transform parent, Vector3 at, string coat)
        {
            var person = Group("Resident", parent);
            person.localPosition = at;
            Box("Coat", person, Vector3.up * 1.2f, new Vector3(.8f, 1.5f, .66f), coat);
            Box("Head", person, Vector3.up * 2.3f, Vector3.one * .67f, "#AE9984");
            return person;
        }

        private void BuildStreetAftermath(E0Session session)
        {
            var r = session.Round;
            Vector3 At(string id) => Center(_board.Find(id).Bounds);
            var market = At(r.Map.market);
            var works = At(r.Sites.factory);
            var square = At("square");
            switch (_drawnEnding)
            {
                case RewindEnding.E1Collision:
                    var crash = StreetDetail("Wreckage at F7", Center(r.Sites.crossing.Cell), 2.1f);
                    for (int i = 0; i < 7; i++)
                        Box("Broken cargo board", crash, new Vector3((i-3)*.77f, .6f, i%2*1.5f), new Vector3(1.6f, .35f, .6f), "#766351")
                            .localRotation = Quaternion.Euler(0, 32*i, 9*i);
                    var iron = StreetDetail("Warehouse frame", At(r.Map.warehouse), 2.4f);
                    for (int i = 0; i < 4; i++)
                        Box("Burnt upright", iron, new Vector3((i%2-.5f)*9, 3.5f, (i/2-.5f)*9), new Vector3(.85f, 7, .85f), "#453F39");
                    Box("Folded tin sheet", iron, Vector3.up*5.6f, new Vector3(11,.65f,5), "#746C60").localRotation = Quaternion.Euler(18,0,14);
                    var awning = StreetDetail("Torn market awning", market, 2.8f);
                    for (int i=0; i<5; i++)
                        Box("Ragged canvas",awning,new Vector3(i*2-4,3.8f,0),new Vector3(1.3f,.38f,3+i%3),"#6B4F45").localRotation=Quaternion.Euler(i*9,0,0);
                    statue = StreetStatue(StreetDetail("Council glass and fallen bronze",square,3.1f));
                    break;
                case RewindEnding.E2Factory:
                    var crater = StreetDetail("Factory crater",works,1.3f);
                    Facet("Blackened floor",crater,Vector3.up*.85f,new Vector3(_unit*2.45f,.55f,_unit*1.9f),"#493D36");
                    for (int i=0;i<8;i++)
                    {
                        float angle = i*Mathf.PI/4;
                        var rim = Box("Fallen roof",crater,new Vector3(Mathf.Cos(angle)*_unit,.95f,Mathf.Sin(angle)*_unit*.82f),
                            new Vector3(4,1,2),"#72685C");
                        rim.localRotation = Quaternion.Euler(0,-angle*Mathf.Rad2Deg,16);
                    }
                    var gate = StreetDetail("Broken works gate", works + Vector3.back*_unit, 2f);
                    Box("Crooked hinge", gate, Vector3.up*2, new Vector3(.7f,4,.7f),"#645A4E");
                    Box("Festival ribbon",gate,new Vector3(1.2f,3,0),new Vector3(2,.44f,.29f),"#AB9764");
                    break;
                case RewindEnding.UndergroundEcho:
                    foreach (var id in new[] {"square", r.Map.garage, r.Sites.workers, "school"})
                    {
                        var breakAt = StreetDetail("Ground fracture "+id, At(id), 1.1f + .28f*streetDetails.Count);
                        for (int i=0;i<4;i++)
                            Box("Split seam",breakAt,new Vector3(i*1.5f-2.3f,1.12f,(i%2)*1.1f),new Vector3(2.5f,.2f,.65f),"#514D48")
                                .localRotation=Quaternion.Euler(0,i%2==0?-30:30,0);
                    }
                    var pit = StreetDetail("Flooded garage ramp",At(r.Map.garage),1.7f);
                    Facet("Rim of the sinkhole",pit,Vector3.up*.93f,new Vector3(_unit*1.93f,.45f,_unit*1.50f),"#504D44");
                    Facet("Water in the subsidence",pit,Vector3.up*1.2f,new Vector3(_unit*1.6f,.14f,_unit*1.13f),"#688986");
                    statue = StreetStatue(StreetDetail("Sinking square monument",square,1.7f));
                    var water = StreetDetail("Water beneath the market",market,2.6f);
                    Box("Floodwater",water,Vector3.up*.95f,new Vector3(_unit*1.7f,.3f,_unit*.9f),"#6C827A");
                    var tower = StreetDetail("Clock hand falls",At("pump"),2.7f);
                    clockHand=Box("Clock hand",tower,Vector3.up*6,new Vector3(.5f,.4f,3.2f),"#9B895D");
                    break;
                case RewindEnding.E3Sacrifice:
                    var yard=StreetDetail("Signed yard remains",At(r.Sites.reserve),1.3f);
                    Facet("Smoking foundation",yard,Vector3.up*.88f,new Vector3(_unit*1.5f,.32f,_unit*1.15f),"#574A43");
                    for (int i=0;i<3;i++)
                        Box("Wall still standing",yard,new Vector3((i-1)*3.5f,1.6f,-5),new Vector3(3.3f,3.2f,.8f),"#938574");
                    var banners=StreetDetail("Reconstruction banners",At("council"),2.8f);
                    for(int i=0;i<5;i++)
                        Box("Council bunting",banners,new Vector3((i-2)*2,5.1f+.18f*Mathf.Abs(i-2),-3),new Vector3(1.65f,.9f,.32f),i%2==0?"#BAA270":"#A37362");
                    break;
                case RewindEnding.E4Safe:
                    var plaza=StreetDetail("Sunken green plaza",At(r.Map.garage),3.15f);
                    Box("Shallow planted court",plaza,Vector3.up*.83f,new Vector3(_unit*1.7f,.36f,_unit*1.6f),"#879B7D");
                    var park=StreetDetail("Park at the former works",works,3.25f);
                    Box("Park lawn",park,Vector3.up*.83f,new Vector3(_unit*2,.38f,_unit*1.65f),"#91A586");
                    for(int i=0;i<5;i++)
                    {
                        Vector3 pos=new Vector3((i%3-1)*4.2f,0,(i/3-.5f)*5);
                        Box("Young trunk",park,pos+Vector3.up*2,new Vector3(.6f,3,.6f),"#81705D");
                        Facet("Young crown",park,pos+Vector3.up*4.4f,new Vector3(3.3f,4.2f,3.4f),"#779680");
                    }
                    var bank=StreetDetail("Open waterway",Vector3.zero,3.35f);
                    DrawTrace("Daylit water",bank,r.Map.oldChannel,1.05f,"#80B2AD",.33f);
                    var children=StreetDetail("Morning in the square",square,1.5f);
                    StreetStatue(children);
                    childStart=new Vector3(-4,0,-3);
                    walkingChild=Figure(children,childStart,"#B58B6B");
                    Figure(children,new Vector3(3,0,2),"#879AAA");
                    break;
            }
        }

        private void LeaveCrossing(Transform vehicle, Vector2Int[] approach, float progress)
        {
            if (progress <= 0 || approach.Length < 2) return;
            var end = approach[approach.Length - 1];
            var forward = end - approach[approach.Length - 2];
            var right = new Vector2Int(forward.y, -forward.x);
            var exit = forward;
            if (_board.StreetAt(end + exit) == Street.None) exit = right;
            if (_board.StreetAt(end + exit) == Street.None) exit = -right;
            if (_board.StreetAt(end + exit) == Street.None) return;
            var next = end + exit;
            var last = _board.StreetAt(next + exit) == Street.None ? next : next + exit;
            var offset = Center(last) - Center(end);
            vehicle.position = Center(end) + offset * Mathf.Clamp01(progress) + Vector3.up * .3f;
            vehicle.rotation = Quaternion.LookRotation(offset);
        }

        private void AnimateStreetAftermath(E0Session session, float t)
        {
            for(int i=0;i<streetDetails.Count;i++)
            {
                float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(revealAt[i],revealAt[i]+.68f,t));
                var item=streetDetails[i];
                item.gameObject.SetActive(weight>0);
                item.localScale=new Vector3(1,Mathf.Max(.002f,weight),1);
            }
            if(statue) statue.localRotation=Quaternion.Euler(0,0,-82*Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.3f,3.9f,t)));
            if(clockHand)
            {
                float fall=Mathf.SmoothStep(0,1,Mathf.InverseLerp(3f,4.3f,t));
                clockHand.localPosition=Vector3.up*Mathf.Lerp(6,.9f,fall);
                clockHand.localRotation=Quaternion.Euler(0,0,78*fall);
            }
            if(walkingChild) walkingChild.localPosition=childStart + Vector3.right*5*Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.6f,3.2f,t));
            if(_drawnEnding==RewindEnding.E4Safe)
            {
                float growth=Mathf.SmoothStep(0,1,Mathf.InverseLerp(3.05f,3.65f,t));
                var finalScale = new Vector3(1,Mathf.Max(.012f,1-growth),1);
                _plots[session.Round.Map.garage].localScale = finalScale;
                _plots[session.Round.Sites.factory].localScale = finalScale;
            }
        }
    }
}
