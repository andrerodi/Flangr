namespace AndRod.Flangr.Domain.Security;

/// <summary>What a signed-in user may do. A higher value includes everything below it.</summary>
public enum Role
{
    /// <summary>Can look, cannot change anything.</summary>
    Viewer = 1,

    /// <summary>Can change the configuration of the data flow.</summary>
    Engineer = 2,

    /// <summary>Can also manage users and sign-in settings.</summary>
    Admin = 3,
}
