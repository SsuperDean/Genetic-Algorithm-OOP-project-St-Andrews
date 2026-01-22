using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Linq;

namespace GenAlgo
{
    // =========================
    // GLOBALS (unchanged)
    // =========================
    public static class AppGlobals
    {
        public static List<StudentCourses> studentcourses = new List<StudentCourses>();
        public static List<Courses> courses = new List<Courses>();
        public static List<Rooms> rooms = new List<Rooms>();
        public static List<TeacherCourses> Teachers = new List<TeacherCourses>();
        public static List<WeekPeriods> Periods = new List<WeekPeriods>();
        public static List<Teachers> TeachersFullInfo = new List<Teachers>();
        public static List<StudentGroup> AllStudentGroups = new List<StudentGroup>();

        public static Random rng = new Random();

        public static int PeriodNumber = 3;
        public static int GenePooleNumber = 100;
        public static int GenerationsNo = 500;
        public static int EliteCount = 10;
        public static double MutationRate = 0.2;
    }

    // =========================
    // DOMAIN MODELS
    // =========================
    public class StudentGroup
    {
        public int StudentGroupID { get; set; }
        public int CourseID { get; set; }
        public List<int> StudentIDs { get; set; } = new List<int>();

        public StudentGroup(int id, int courseId)
        {
            StudentGroupID = id;
            CourseID = courseId;
        }
    }

    // =========================
    // ABSTRACT GENE
    // =========================
    public abstract class Gene
    {
        public abstract Gene Clone();
    }

    // =========================
    // CONCRETE GENE
    // =========================
    public class ClassGene : Gene
    {
        public int CourseID;
        public int TeacherID;
        public int RoomID;
        public int[] PeriodID;
        public StudentGroup GroupPopulation;

        public override Gene Clone()
        {
            return new ClassGene
            {
                CourseID = CourseID,
                TeacherID = TeacherID,
                RoomID = RoomID,
                PeriodID = (int[])PeriodID.Clone(),
                GroupPopulation = GroupPopulation
            };
        }
    }

    // =========================
    // ABSTRACT CHROMOSOME
    // =========================
    public abstract class Chromosome
    {
        public List<Gene> Genes { get; protected set; } = new List<Gene>();
        public int Fitness { get; protected set; }

        public abstract void EvaluateFitness();
        public abstract Chromosome Crossover(Chromosome other);
        public abstract void Mutate();

        public virtual Chromosome Clone()
        {
            var clone = (Chromosome)MemberwiseClone();
            clone.Genes = Genes.Select(g => g.Clone()).ToList();
            return clone;
        }
    }

    // =========================
    // TIMETABLE CHROMOSOME
    // =========================
    public class TimetableChromosome : Chromosome
    {
        public TimetableChromosome(List<ClassGene> genes)
        {
            Genes = genes.Cast<Gene>().ToList();
        }

        public override void EvaluateFitness()
        {
            int fitness = 0;

            var teacher = new Dictionary<int, List<int>>();
            var room = new Dictionary<int, List<int>>();
            var student = new Dictionary<int, List<int>>();

            foreach (ClassGene g in Genes)
            {
                foreach (int p in g.PeriodID)
                {
                    teacher.Add(g.TeacherID, new List<int>());
                    room.Add(g.RoomID, new List<int>());

                    teacher[g.TeacherID].Add(p);
                    room[g.RoomID].Add(p);

                    foreach (int s in g.GroupPopulation.StudentIDs)
                    {
                        student.Add(s, new List<int>());
                        student[s].Add(p);
                    }
                }
            }

            Fitness =
                -Penalty(teacher)
                - Penalty(room)
                - Penalty(student);
        }

        private int Penalty(Dictionary<int, List<int>> map)
        {
            int p = 0;
            foreach (var v in map.Values)
                foreach (var g in v.GroupBy(x => x))
                    if (g.Count() > 1)
                        p += (g.Count() - 1) * (g.Count() - 1);
            return p;
        }

        public override Chromosome Crossover(Chromosome other)
        {
            var b = (TimetableChromosome)other;
            var child = new List<ClassGene>();

            var aByCourse = Genes.Cast<ClassGene>().GroupBy(g => g.CourseID);
            var bByCourse = b.Genes.Cast<ClassGene>()
                                   .GroupBy(g => g.CourseID)
                                   .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var a in aByCourse)
            {
                var ga = a.ToList();
                var gb = bByCourse[a.Key];

                child.AddRange(
                    CountConflicts(ga) <= CountConflicts(gb) ? ga : gb
                );
            }

            return new TimetableChromosome(child);
        }

        public override void Mutate()
        {
            foreach (ClassGene g in Genes)
            {
                if (AppGlobals.rng.NextDouble() < AppGlobals.MutationRate)
                    g.TeacherID = AppGlobals.Teachers
                        .Where(t => t.CourseID == g.CourseID)
                        .OrderBy(_ => AppGlobals.rng.Next())
                        .First().TeacherID;

                if (AppGlobals.rng.NextDouble() < AppGlobals.MutationRate)
                    g.RoomID = AppGlobals.rooms
                        .OrderBy(_ => AppGlobals.rng.Next())
                        .First().RoomID;

                if (AppGlobals.rng.NextDouble() < AppGlobals.MutationRate)
                {
                    int slot = AppGlobals.rng.Next(g.PeriodID.Length);
                    g.PeriodID[slot] = AppGlobals.Periods
                        .Where(p => p.Accessible)
                        .OrderBy(_ => AppGlobals.rng.Next())
                        .First().PeriodID;
                }
            }
        }

        private int CountConflicts(List<ClassGene> genes)
        {
            int c = 0;
            c += genes.SelectMany(g => g.PeriodID).GroupBy(x => x).Sum(g => g.Count() - 1);
            c += genes.GroupBy(g => g.TeacherID).Sum(g => g.Count() - 1);
            c += genes.GroupBy(g => g.RoomID).Sum(g => g.Count() - 1);
            c += genes.SelectMany(g => g.GroupPopulation.StudentIDs)
                      .GroupBy(x => x).Sum(g => g.Count() - 1);
            return c;
        }
    }

    // =========================
    // GA ENGINE
    // =========================
    public class GeneticAlgorithmEngine
    {
        public Chromosome Run()
        {
            var population = CreatePopulation();

            for (int gen = 0; gen < AppGlobals.GenerationsNo; gen++)
            {
                population.ForEach(p => p.EvaluateFitness());

                var elites = population
                    .OrderByDescending(p => p.Fitness)
                    .Take(AppGlobals.EliteCount)
                    .Select(p => p.Clone())
                    .ToList();

                var next = new List<Chromosome>(elites);

                while (next.Count < AppGlobals.GenePooleNumber)
                {
                    var a = elites[AppGlobals.rng.Next(elites.Count)];
                    var b = elites[AppGlobals.rng.Next(elites.Count)];
                    if (a == b) continue;

                    var child = a.Crossover(b);
                    child.Mutate();
                    child.EvaluateFitness();
                    next.Add(child);
                }

                population = next;

                if (gen % 50 == 0)
                    Console.WriteLine($"Gen {gen} | Best {population.Max(p => p.Fitness)} | Avg {(int)population.Average(p => p.Fitness)}");
            }

            return population.OrderByDescending(p => p.Fitness).First();
        }

        private List<Chromosome> CreatePopulation()
        {
            var list = new List<Chromosome>();
            for (int i = 0; i < AppGlobals.GenePooleNumber; i++)
                list.Add(new TimetableChromosome(Program.CreateChromosome()));
            return list;
        }
    }

    // =========================
    // PROGRAM
    // =========================
    class Program
    {
        static void Main()
        {
            string cStr = ConfigurationManager.ConnectionStrings["dbSCon"].ToString();
            dbRead(cStr);

            AppGlobals.studentcourses = DataRead.GetData<StudentCourses>(cStr, "SELECT * FROM StudentCourses");
            AppGlobals.courses = DataRead.GetData<Courses>(cStr, "SELECT * FROM Courses");
            AppGlobals.rooms = DataRead.GetData<Rooms>(cStr, "SELECT * FROM Rooms");
            AppGlobals.Teachers = DataRead.GetData<TeacherCourses>(cStr, "SELECT * FROM TeacherCourses");
            AppGlobals.Periods = DataRead.GetData<WeekPeriods>(cStr, "SELECT * FROM WeekPeriods");
            AppGlobals.TeachersFullInfo = DataRead.GetData<Teachers>(cStr, "SELECT * FROM Teachers");

            var engine = new GeneticAlgorithmEngine();
            var best = (TimetableChromosome)engine.Run();

            PrintConflicts(best.Genes.Cast<ClassGene>().ToList());

            Console.ReadLine();
        }

        public static List<ClassGene> CreateChromosome()
        {
            var genes = new List<ClassGene>();
            var groups = CreateStudentGroups(AppGlobals.studentcourses, AppGlobals.courses);

            foreach (var g in groups)
            {
                genes.Add(new ClassGene
                {
                    CourseID = g.CourseID,
                    GroupPopulation = g,
                    TeacherID = AppGlobals.Teachers.First(t => t.CourseID == g.CourseID).TeacherID,
                    RoomID = AppGlobals.rooms.First().RoomID,
                    PeriodID = AppGlobals.Periods.Where(p => p.Accessible)
                                  .OrderBy(_ => AppGlobals.rng.Next())
                                  .Take(AppGlobals.PeriodNumber)
                                  .Select(p => p.PeriodID)
                                  .ToArray()
                });
            }
            return genes;
        }

        static List<StudentGroup> CreateStudentGroups(List<StudentCourses> students, List<Courses> courses)
        {
            int gid = 1;
            var result = new List<StudentGroup>();

            foreach (var c in courses)
            {
                var ids = students.Where(s => s.CourseID == c.CourseID)
                                  .Select(s => s.StudentID).ToList();
                if (!ids.Any()) continue;

                var g = new StudentGroup(gid++, c.CourseID);
                foreach (var id in ids)
                    g.StudentIDs.Add(id);
                result.Add(g);
            }

            AppGlobals.AllStudentGroups = result;
            return result;
        }

        static void PrintConflicts(List<ClassGene> genes)
        {
            var map = new Dictionary<int, List<int>>();
            foreach (var g in genes)
            {
                map.Add(g.TeacherID, new List<int>());
                map[g.TeacherID].AddRange(g.PeriodID);
            }
            Console.WriteLine("Total Conflicts: " +
                map.Values.Sum(v => v.GroupBy(x => x).Count(g => g.Count() > 1)));
        }

        static void dbRead(string cStr)
        {
            var c = new SqlConnection(cStr);
            c.Open();
        }
    }
}
