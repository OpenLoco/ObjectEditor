using Microsoft.AspNetCore.Identity;

namespace Definitions.Database;

public class TblUser : IdentityUser<UniqueObjectId>, IHasId
{
	public ICollection<TblUserAuthor> LinkedAuthors { get; set; } = [];
	public ICollection<TblUserObjectLike> LikedObjects { get; set; } = [];
}
