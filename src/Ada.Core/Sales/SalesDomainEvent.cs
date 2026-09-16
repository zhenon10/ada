namespace Ada.Core.Sales;

/// <summary>
/// Provider-independent sales-domain events raised while <see cref="SalesConversationTracker"/>
/// applies a <see cref="SalesContextUpdate"/>. Kept separate from the voice-transport
/// <c>Ada.Core.Events.VoiceSessionEvent</c> model — these describe what happened in the sales
/// conversation, not the state of the audio connection. A future CRM layer can consume these
/// directly; for v0.2 they are structured logged only.
/// </summary>
public abstract record SalesDomainEvent;

public sealed record SalesStateChanged(SalesState From, SalesState To) : SalesDomainEvent;

public sealed record LeadInformationUpdated(LeadQualification LeadScore) : SalesDomainEvent;

public sealed record PainPointDetected(string PainPoint) : SalesDomainEvent;

public sealed record ObjectionDetected(string Objection) : SalesDomainEvent;

public sealed record InterestDetected(SignalLevel Level) : SalesDomainEvent;

public sealed record AppointmentRequested(string? Preference) : SalesDomainEvent;

public sealed record DoNotCallRequested : SalesDomainEvent;

public sealed record ConversationSummaryUpdated(string Summary) : SalesDomainEvent;
