using CivicLens.Publication.Contracts;

namespace CivicLens.PublicWeb.Publication;

/// <summary>The bills on this site from the Congress of the page that began in one chamber, how many of them passed a chamber, and how many have no known stage.</summary>
public sealed record OfficialBillBaseRateData(PublishedChamber OriginChamber, int Bills, int PassedChamber, int UnknownStage);
