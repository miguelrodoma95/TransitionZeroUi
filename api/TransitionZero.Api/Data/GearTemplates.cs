namespace TransitionZero.Api.Data;

public static class GearTemplates
{
    public static readonly IReadOnlyDictionary<string, (string Category, string[] Items)[]> ByDiscipline =
        new Dictionary<string, (string, string[])[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["run"] = [
                ("Race Kit", ["Race shoes", "Race bib & belt or pins", "Running watch", "Race outfit"]),
                ("Nutrition", ["Energy gels", "Electrolytes", "Race-morning breakfast", "Water bottle"]),
                ("Clothing", ["Warm layer for the start", "Post-race change of clothes"]),
                ("Documents", ["Photo ID", "Registration confirmation"]),
                ("Health & Care", ["Sunscreen", "Anti-chafe balm", "Blister plasters", "Any medication"])
            ],
            ["triathlon"] = [
                ("Swim", ["Wetsuit", "Goggles", "Swim cap", "Tri suit"]),
                ("Bike", ["Bike", "Helmet", "Cycling shoes", "Spare tube & CO2 / pump", "Bike bottles"]),
                ("Run", ["Run shoes", "Race belt", "Cap or visor"]),
                ("Nutrition", ["Energy gels", "Electrolytes", "Race-morning breakfast"]),
                ("Transition", ["Towel", "Sunscreen", "Anti-chafe balm"]),
                ("Documents", ["Photo ID", "Registration confirmation"])
            ],
            ["hyrox"] = [
                ("Race Kit", ["Shoes with good grip", "Race outfit", "Running watch"]),
                ("Nutrition", ["Energy gels", "Electrolytes", "Race-morning breakfast", "Water bottle"]),
                ("Clothing", ["Warm layer", "Post-race change of clothes"]),
                ("Documents", ["Photo ID", "Registration confirmation"]),
                ("Health & Care", ["Sunscreen", "Anti-chafe balm", "Any medication"])
            ],
            ["cycling"] = [
                ("Bike", ["Bike", "Helmet", "Cycling shoes", "Spare tubes", "CO2 / mini pump", "Multi-tool"]),
                ("Kit", ["Jersey & bib shorts", "Cycling gloves", "Sunglasses", "Rain jacket / gilet"]),
                ("Nutrition", ["Energy bars & gels", "Electrolytes", "Two bottles"]),
                ("Documents", ["Photo ID", "Registration confirmation"]),
                ("Clothing", ["Warm layer / arm warmers", "Post-ride change of clothes"])
            ],
            ["swim"] = [
                ("Swim", ["Wetsuit", "Goggles", "Swim cap", "Tow float"]),
                ("Clothing", ["Warm layers for before & after", "Towel", "Change of clothes"]),
                ("Nutrition", ["Energy gel / snack", "Water bottle", "Warm drink for after"]),
                ("Documents", ["Photo ID", "Registration confirmation"]),
                ("Health & Care", ["Sunscreen", "Ear plugs", "Any medication"])
            ],
            ["generic"] = [
                ("Race Kit", ["Race outfit", "Race shoes", "Running watch"]),
                ("Nutrition", ["Snacks / gels", "Electrolytes", "Water bottle"]),
                ("Clothing", ["Warm layer", "Post-race change of clothes"]),
                ("Documents", ["Photo ID", "Registration confirmation"]),
                ("Health & Care", ["Sunscreen", "Any medication"])
            ]
        };
}
