using System;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using Firebase;
using Firebase.Auth;
using Firebase.Extensions;
using TMPro;

public class AuthManager : MonoBehaviour
{
    [Header("Auth UI Panels")]
    public GameObject authPanel;
    public GameObject mainAppPanel;

    [Header("Input Fields")]
    public TMP_InputField emailInput;
    public TMP_InputField passwordInput;

    [Header("Buttons & Feedback")]
    public Button loginButton;
    public Button signUpButton;
    public TMP_Text statusText;

    public static event Action<FirebaseUser> OnUserAuthenticated;
    // AppFlow listens to these two, so it knows exactly which button worked
    // (no matter which page or which AuthManager it came from).
    public static event Action<FirebaseUser> OnSignedUp;
    public static event Action<FirebaseUser> OnLoggedIn;

    private enum AuthKind { Remembered, SignedUp, LoggedIn }

    private FirebaseAuth auth;
    private bool isFirebaseReady = false;
    private bool isBusy = false;

    void Awake()
    {
        if (loginButton != null) loginButton.interactable = false;
        if (signUpButton != null) signUpButton.interactable = false;

        SetStatus("Initializing Firebase...", false);

        FirebaseInit.CheckDependencies().ContinueWithOnMainThread(task =>
        {
            if (task.Result != DependencyStatus.Available)
            {
                SetStatus($"Firebase setup error: {task.Result}", true);
                Debug.LogError($"Could not resolve Firebase dependencies: {task.Result}");
                return;
            }

            auth = FirebaseAuth.DefaultInstance;
            isFirebaseReady = true;

            if (loginButton != null) loginButton.interactable = true;
            if (signUpButton != null) signUpButton.interactable = true;

            SetStatus("Already have an account? Log in.\nNew here? Sign up.", false);

            if (auth.CurrentUser != null)
            {
                FirebaseUser cachedUser = auth.CurrentUser;
                cachedUser.ReloadAsync().ContinueWithOnMainThread(reloadTask =>
                {
                    if (reloadTask.IsFaulted || reloadTask.IsCanceled || auth.CurrentUser == null)
                    {
                        auth.SignOut();
                        SetStatus("Already have an account? Log in.\nNew here? Sign up.", false);
                    }
                    else
                    {
                        HandleAuthSuccess(auth.CurrentUser, "Welcome back!", AuthKind.Remembered);
                    }
                });
            }
        });
    }

    public void SignUp()
    {
        if (!ValidateInputs(out string email, out string password)) return;

        SetBusy(true, "Creating account...");

        auth.CreateUserWithEmailAndPasswordAsync(email, password)
            .ContinueWithOnMainThread(task =>
            {
                SetBusy(false, "");

                if (task.IsCanceled)
                {
                    SetStatus("Sign up was cancelled.", true);
                    return;
                }

                if (task.IsFaulted)
                {
                    SetStatus(GetFriendlyAuthError(task.Exception, isSignUp: true), true);
                    Debug.LogWarning($"SignUp failed: {task.Exception}");
                    return;
                }

                HandleAuthSuccess(task.Result.User, "Account created! Welcome.", AuthKind.SignedUp);
            });
    }

    public void LogIn()
    {
        if (!ValidateInputs(out string email, out string password)) return;

        SetBusy(true, "Logging in...");

        auth.SignInWithEmailAndPasswordAsync(email, password)
            .ContinueWithOnMainThread(task =>
            {
                SetBusy(false, "");

                if (task.IsCanceled)
                {
                    SetStatus("Login was cancelled.", true);
                    return;
                }

                if (task.IsFaulted)
                {
                    SetStatus(GetFriendlyAuthError(task.Exception, isSignUp: false), true);
                    Debug.LogWarning($"LogIn failed: {task.Exception}");
                    return;
                }

                HandleAuthSuccess(task.Result.User, "Logged in successfully!", AuthKind.LoggedIn);
            });
    }

    public void SignOut()
    {
        if (auth != null && auth.CurrentUser != null)
        {
            auth.SignOut();
        }

        // AppFlow switches the pages when it's in the scene
        if (AppFlow.Instance == null)
        {
            if (mainAppPanel != null) mainAppPanel.SetActive(false);
            if (authPanel != null) authPanel.SetActive(true);
        }
        if (passwordInput != null) passwordInput.text = "";

        SetStatus("Already have an account? Log in.\nNew here? Sign up.", false);
    }

    public string GetCurrentUserId()
    {
        return auth?.CurrentUser?.UserId ?? "";
    }

    private bool ValidateInputs(out string email, out string password)
    {
        email = emailInput != null ? emailInput.text.Trim() : "";
        password = passwordInput != null ? passwordInput.text : "";

        if (!isFirebaseReady)
        {
            SetStatus("Firebase is still starting up. Please wait.", true);
            return false;
        }

        if (isBusy) return false;

        if (string.IsNullOrEmpty(email) || !email.Contains("@"))
        {
            SetStatus("Please enter a valid email address.", true);
            return false;
        }

        if (string.IsNullOrEmpty(password) || password.Length < 6 || !Regex.IsMatch(password, @"\d"))
        {
            SetStatus("Password must be at least 6 characters including numbers.", true);
            return false;
        }

        return true;
    }

    private void HandleAuthSuccess(FirebaseUser user, string message, AuthKind kind)
    {
        SetStatus(message, false);
        Debug.Log($"Authenticated User UID: {user.UserId} | Email: {user.Email} ({kind})");

        // When AppFlow is in the scene it decides which page comes next.
        // Switching panels here as well made two scripts fight (and could flash the camera).
        if (AppFlow.Instance == null)
        {
            if (authPanel != null) authPanel.SetActive(false);
            if (mainAppPanel != null) mainAppPanel.SetActive(true);
        }

        OnUserAuthenticated?.Invoke(user);
        if (kind == AuthKind.SignedUp) OnSignedUp?.Invoke(user);
        else if (kind == AuthKind.LoggedIn) OnLoggedIn?.Invoke(user);
    }

    private void SetBusy(bool busy, string message)
    {
        isBusy = busy;
        bool enableButtons = isFirebaseReady && !busy;

        if (loginButton != null) loginButton.interactable = enableButtons;
        if (signUpButton != null) signUpButton.interactable = enableButtons;

        if (!string.IsNullOrEmpty(message))
        {
            SetStatus(message, false);
        }
    }

    private void SetStatus(string message, bool isError)
    {
        if (statusText == null) return;
        statusText.text = message;
        statusText.color = isError ? new Color(0.95f, 0.3f, 0.3f) : new Color(0.85f, 0.95f, 0.85f);
    }

    private string GetFriendlyAuthError(AggregateException exception, bool isSignUp)
    {
        if (exception == null)
        {
            return isSignUp
                ? "Could not create account. Please try again."
                : "You are a new user, sign up instead!";
        }

        foreach (var inner in exception.Flatten().InnerExceptions)
        {
            if (inner is FirebaseException fbEx)
            {
                switch ((AuthError)fbEx.ErrorCode)
                {
                    case AuthError.EmailAlreadyInUse:
                        return "You are already registered. Press Log In instead.";
                    case AuthError.UserNotFound:
                    case AuthError.InvalidCredential:
                        return isSignUp
                            ? "Could not create account. Check your email and password."
                            : "You are a new user, sign up instead!";
                    case AuthError.WrongPassword:
                        return "Incorrect password. Try again or press Sign Up if new.";
                    case AuthError.InvalidEmail:
                        return "Invalid email format.";
                    case AuthError.WeakPassword:
                        return "Password must be at least 6 characters including numbers.";
                    case AuthError.NetworkRequestFailed:
                        return "Network error. Check your internet connection.";
                }
            }
        }

        return isSignUp
            ? "Could not create account. Please check your details and try again."
            : "You are a new user, sign up instead!";
    }
}