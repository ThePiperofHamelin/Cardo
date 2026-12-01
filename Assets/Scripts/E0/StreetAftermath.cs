using Mirrorhold.BuildingDescriptions;

namespace Mirrorhold.E0
{
    public static class StreetAftermath
    {
        public static BuildingCondition Condition(E0Session session, string id)
        {
            var round = session.Round;
            if (id == null || round == null) return BuildingCondition.AsFound;
            switch (session.Submitted.Ending)
            {
                case RewindEnding.E1Collision:
                    if (id == round.Map.warehouse || id == round.Sites.factory || id == round.Map.market ||
                        id == "school" || id == "council" || id == "square" || id == round.Sites.workers) return BuildingCondition.Burnt;
                    break;
                case RewindEnding.E2Factory:
                    if (id == round.Sites.factory) return BuildingCondition.Burnt;
                    break;
                case RewindEnding.UndergroundEcho:
                    if (id == "square" || id == "council" || id == "pump" || id == "school" || id == round.Map.market ||
                        id == round.Map.garage || round.Board.Find(id).Use == PlotUse.Housing) return BuildingCondition.Subsided;
                    break;
                case RewindEnding.E3Sacrifice:
                    if (id == round.Sites.reserve || id == "council") return BuildingCondition.Contained;
                    break;
                case RewindEnding.E4Safe:
                    if (id == round.Map.garage || id == round.Sites.factory || id == "square" || id == "pump")
                        return BuildingCondition.Renewed;
                    break;
            }
            return BuildingCondition.AsFound;
        }

        public static string Title(RewindEnding ending) => ending switch
        {
            RewindEnding.E1Collision => "Two trucks collide",
            RewindEnding.E2Factory => "The factory at night",
            RewindEnding.UndergroundEcho => "Underground echo",
            RewindEnding.E3Sacrifice => "The walled yard",
            RewindEnding.E4Safe => "The cycle turns again",
            _ => "The first water main"
        };

        public static string[] Pages(StreetMemory visit)
        {
            switch (visit.ending)
            {
                case RewindEnding.E1Collision:
                    return new[] {
                        "You step out of the studio with the pencil still behind your ear. At F7 two cabs stand nose to nose. A strip of market canvas hangs across one windscreen. From the driver's seat you can see the stall. You cannot see the turning.",
                        "You walk the line the trucks took. The warehouse is a row of black columns with its tin roof hanging between them. Beyond it the factory is a hollow in the ground. On the market steps a man tries to straighten a pushcart. The wheel goes round only half a turn.",
                        "Half the old town is open to the sky. There is glass on the council steps. The bronze face above them has run to one side. At the school gate you put out a hand for the old red writing. The wall comes away, black, on your fingers. A woman sits by the bare rods of her balcony, listening for the next ambulance."
                    };
                case RewindEnding.E2Factory:
                    string detail = !visit.west ? "Your pencil sent the loading gate out onto the freight lane. The gate still opens that way. One hinge is all that holds it." :
                        !visit.escape ? "At the workers' gate the arrows on your drawing end against a wall. Out here a line of muddy shoeprints ends in the same place." :
                        "Someone has unrolled a hose as far as the factory door. It lies flat. At the pump you remember leaving the little brass handle turned away from the feed.";
                    return new[] {
                        "You push open the studio door. The crossing is clear. Farther along, beyond the factory fence, the cloud you saw through the window is folding in on itself. Ash settles on the page in your hand.",
                        detail + " Where the works stood there is a black bowl. A yellow ribbon is still tied to the wire. Its loose end was singed away.",
                        "You used to call this place the Undying Sun. The nearest roofs are gone. A pane of glass keeps tapping in a frame until somebody reaches up to steady it. The sirens carry on long after you have shut your eyes."
                    };
                case RewindEnding.UndergroundEcho:
                    return new[] {
                        "You leave the studio when the glass in the door starts to sing. No flame shows above the rooftops. Beneath your shoes a tremor runs the length of the old waterway. In your notebook the garage still sits on that line.",
                        "The square folds in. The bronze hand goes first, torch and all. Where the garage ramp should be, dark water rises between broken columns. A crack crosses the flats and forks at the school wall. You know that joint in the brick. You drew it once.",
                        "A fortnight later you walk out again. The balconies are empty. Water from the pumping station is running under Martha's old stall. At last something moves on the clock face. A hand drops to the pavement. In the quiet you can hear the little crack it makes."
                    };
                case RewindEnding.E3Sacrifice:
                    return new[] {
                        "You come out of the studio a week later. There are fresh banners at the council and two children running beneath them. The market is open. Beyond the yard wall a wisp of smoke rises perfectly straight.",
                        "The wall has held. You go through the gate looking for the reserve store. There is a shallow crater and a black iron latch with nothing left to fasten. A passer-by asks when the smell will be gone.",
                        "You turn back a page. There is the square you drew around this place. Under it is your signature. You know the little break in the last stroke. You had to sharpen the pencil there."
                    };
                case RewindEnding.E4Safe:
                    string water = visit.oldFeed ? "Water runs in the old channel where you left the damaged reach clear." :
                        "Water comes in by the relief channel. Beside the old main the stones have had time to dry.";
                    return new[] {
                        "You open your eyes. The studio window is full of sun. You go downstairs and wait at the turning. One truck passes. Later the other turns into the west yard. A child finishes crossing between them.",
                        water + " The workers come out by the footpath. You stand aside for them. On the square two children sit eating ice cream beneath the mottled bronze hand. Someone has swept the cigarette ends from its feet.",
                        "You come this way in other summers. Grass takes in the old garage steps, down into a little sunken square. The waterway lies open. The works have moved and young trees stand inside the old fence. For a moment you look for a pencil. Then you sit in the shade."
                    };
                default:
                    return new[] {
                        "You step out of the studio. At the kerb the white line dips into a crack. A little water has gathered in its bend, although the pavement on either side is dry.",
                        "You open the notebook against the wall. Beneath that bend you find the old main, just where you drew it. The paper is dry. When you take your hand away there is a wet mark on your cuff."
                    };
            }
        }
    }
}
