namespace Definitions.Database;

/// <summary>An object liked by a login user. The pair (UserId, ObjectId) is unique.</summary>
public class TblUserObjectLike
{
	public UniqueObjectId UserId { get; set; }
	public TblUser? User { get; set; }
	public UniqueObjectId ObjectId { get; set; }
	public TblObject? Object { get; set; }
	public DateTime CreatedAtUtc { get; set; }
}
