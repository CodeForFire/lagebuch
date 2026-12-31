using LageBuch.Domain;

namespace LageBuch.Persistence;

/// <summary>An Einsatz as read from its file, with what could not be read.</summary>
public sealed record LoadedIncident(Incident Incident, LoadDamage Damage);
