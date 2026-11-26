namespace ServiceCentre.Application.Common;

public class NotFoundException(string resource, object key)
    : Exception($"{resource} '{key}' was not found.");
