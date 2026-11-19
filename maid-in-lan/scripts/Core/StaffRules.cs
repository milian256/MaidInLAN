using System;
using System.Collections.Generic;

namespace MaidInLAN.Core;

/// <summary>Hiring: job candidates, their stats and wages, and how long their work takes.</summary>
public static class StaffRules
{
    public const int MaxStaff = 3;
    public const int CandidatesPerDay = 3;
    /// <summary>Hired staff get actor ids from here on, so they never clash with human players (1, 2, ...).</summary>
    public const int FirstStaffActorId = 100;

    // Base work times in seconds (divided by the employee's Skill)
    public const float TakeOrderSeconds = 1.0f;
    public const float PickUpSeconds = 0.8f;
    public const float ServeSeconds = 0.8f;

    private static readonly string[] Names =
        { "Mika", "Jonas", "Lea", "Ben", "Sora", "Emil", "Nina", "Tobi", "Yuki", "Finn", "Mara", "Leo", "Ida", "Kai" };

    public static int LookFor(StaffRole role) => role == StaffRole.Server ? 2 : 3;

    /// <summary>Three candidates: always one server and one technician, the third is random.</summary>
    /// <param name="takenNames">Names already used by current staff, so nobody appears twice.</param>
    public static List<StaffState> CreateCandidates(int day, Random rng, int firstId, ICollection<string> takenNames)
    {
        var list = new List<StaffState>();
        var freeNames = new List<string>(Array.FindAll(Names, n => !takenNames.Contains(n)));
        for (int i = 0; i < CandidatesPerDay; i++)
        {
            var role = i == 0 ? StaffRole.Server : i == 1 ? StaffRole.Technician
                : (rng.Next(2) == 0 ? StaffRole.Server : StaffRole.Technician);
            float speed = 110 + rng.Next(0, 51);                // 110..160 px/s (the player walks 140)
            float skill = MathF.Round(0.8f + (float)rng.NextDouble() * 0.6f, 1); // 0.8..1.4
            // Good employees are expensive: roughly $20-50 per day.
            int wage = (int)MathF.Round(20 + (speed - 110) / 3f + (skill - 0.8f) * 40 + day / 2f);
            list.Add(new StaffState
            {
                Id = firstId + i,
                Name = TakeRandom(freeNames, rng),
                Role = role,
                Look = LookFor(role),
                Speed = speed,
                Skill = skill,
                DailyWage = wage,
            });
        }
        return list;
    }

    private static string TakeRandom(List<string> names, Random rng)
    {
        if (names.Count == 0) return "Alex";
        int i = rng.Next(names.Count);
        string name = names[i];
        names.RemoveAt(i);
        return name;
    }

    public static string Describe(StaffRole role) => role == StaffRole.Server
        ? "takes orders, fetches them from the counter and serves them"
        : "repairs crashed PCs and reboots the router";
}
