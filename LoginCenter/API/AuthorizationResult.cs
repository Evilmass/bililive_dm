namespace LoginCenter.API
{
    public enum AuthorizationResult
    {
        Success = 0,
        Failure = 1,
        Disabled = 2,
        Timeout = 3,
        Illegal = 4,
        Duplicate = 5
    }
}
