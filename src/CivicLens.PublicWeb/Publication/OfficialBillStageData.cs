using CivicLens.Publication.Contracts;

namespace CivicLens.PublicWeb.Publication;

/// <summary>How many bills that the official sponsored in the Congress of the page reached one furthest stage. A null stage counts the bills whose stage is not known.</summary>
public sealed record OfficialBillStageData(BillFurthestStage? Stage, int Bills);
