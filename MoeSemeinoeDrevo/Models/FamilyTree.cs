namespace MoeSemeinoeDrevo.Models;

public sealed class FamilyTree
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class Person
{
    public long Id { get; set; }
    public long TreeId { get; set; }
    public string FullName { get; set; } = "";
    public string? BirthDate { get; set; }
    public string? BirthPlace { get; set; }
    public string? MaidenName { get; set; }
    public string? DeathDate { get; set; }
    public string? DeathPlace { get; set; }
    public string? Notes { get; set; }
    public string? Evidence { get; set; }
    public string? PhotoPath { get; set; }
}

public sealed class Relationship
{
    public long Id { get; set; }
    public long PersonId { get; set; }
    public long RelatedPersonId { get; set; }
    public string RelationType { get; set; } = "";
    public string? Notes { get; set; }
    public string? Evidence { get; set; }
}