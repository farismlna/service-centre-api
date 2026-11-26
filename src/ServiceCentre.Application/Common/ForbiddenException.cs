namespace ServiceCentre.Application.Common;

// The user is logged in and has the right role, but not for this particular record
// (e.g. a technician editing a ticket assigned to someone else).
public class ForbiddenException(string message) : Exception(message);
