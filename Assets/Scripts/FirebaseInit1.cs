using System.Threading.Tasks;
using Firebase;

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
