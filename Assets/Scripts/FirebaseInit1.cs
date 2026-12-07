using System.Threading.Tasks;
using Firebase;

// FirebaseInit
// AuthManager and DatabaseManager both need Firebase to be checked before they use it.
// Before, each one started its own CheckAndFixDependenciesAsync at the same time.
// Now they share one check. You don't add this to any GameObject; just keep it in Assets/Scripts.
public static class FirebaseInit
{
    static Task<DependencyStatus> check;

    public static Task<DependencyStatus> CheckDependencies()
    {
        if (check == null || check.IsFaulted || check.IsCanceled)
            check = FirebaseApp.CheckAndFixDependenciesAsync();
        return check;
    }
}
