using Disney.Kelowna.Common;
using ClubPenguin.Classic;
using DisneyMobile.CoreUnitySystems;
using UnityEngine;
using UnityEngine.SceneManagement;
using System;
using System.Reflection;
using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using UnityEngine.Assemblies;

namespace MinigameFramework
{
    [AutoStaticsCleanup]
    public partial class MinigameManager : MonoBehaviour
    {
        private static MinigameManager m_instance = null;

        private Minigame m_activeMinigame;

        // Null when playing offline.
        private OnlineMinigame m_onlineMinigame;

        /// <summary>Called when the server has answered what the last game paid.</summary>
        public event System.Action CoinsUpdated;

        public bool IsWaitingForCoins
        {
            get
            {
                return m_onlineMinigame != null && !m_onlineMinigame.IsSettled;
            }
        }

        public static bool IsPaused
        {
            get
            {
                return !(Instance.m_activeMinigame != null) || Instance.m_activeMinigame.IsPaused;
            }
        }

        public int PlayerCoins
        {
            get;
            private set;
        }

        public int LastCoinsEarned
        {
            get;
            private set;
        }

        public int LastCoinsAwarded
        {
            get;
            private set;
        }

        public bool LastCoinsWereDoubled
        {
            get;
            private set;
        }

        public static MinigameManager Instance
        {
            get
            {
                return m_instance;
            }
        }

        public MinigameManager()
        {
            PlayerCoins = 0;
            m_activeMinigame = null;
        }

        public void Awake()
        {
            if (m_instance == null)
            {
                UnityEngine.Object.DontDestroyOnLoad(this);
                m_instance = this;
                ClassicMiniGames.Leaving += OnLeaving;
            }
            else
            {
                DisneyMobile.CoreUnitySystems.Logger.LogWarning(this, "Attempted to create multiple MinigameManagers!");
            }
        }

        public void Shutdown()
        {
            m_instance = null;
            ClassicMiniGames.Leaving -= OnLeaving;
            UnityEngine.Object.Destroy(base.gameObject);
        }

        public void ShowMinigame(EMinigameTypes _type)
        {
            string initialScene = MinigameFactory.GetInitialScene(_type);
            Debug.Log("Loading scene: " + initialScene);
            MinigameAssets.Open(MinigameFactory.GetPack(_type), initialScene);
        }

        public void OnMiniGameLoaded(Minigame _minigame)
        {
            m_activeMinigame = _minigame;
            m_activeMinigame.MusicVolume = ClassicMiniGames.MainGameMusicVolume;
            m_activeMinigame.SFxVolume = ClassicMiniGames.MainGameSFXVolume;
            NGUITools.soundVolume = Mathf.Clamp01(ClassicMiniGames.MainGameSFXVolume);
            m_activeMinigame.ResumeGame();
            StartOnlineMinigame();
        }

        private void StartOnlineMinigame()
        {
            if (m_onlineMinigame != null)
            {
                // The last game was left without ending.
                m_onlineMinigame.End(0);
                m_onlineMinigame = null;
            }
            if (ClassicMiniGames.IsOnline)
            {
                m_onlineMinigame = new OnlineMinigame(m_activeMinigame.GetType().Name);
                m_onlineMinigame.Settled += OnOnlineCoinsSettled;
            }
        }

        private void OnOnlineCoinsSettled(OnlineMinigame _online)
        {
            // The player may have left, or be in another game by now.
            if (_online != m_onlineMinigame)
            {
                return;
            }
            LastCoinsEarned = _online.CoinsBeforeDoubling;
            LastCoinsWereDoubled = _online.WereDoubled;
            LastCoinsAwarded = _online.CoinsPaid;
            PlayerCoins = _online.CoinsPaid;
            if (CoinsUpdated != null)
            {
                CoinsUpdated();
            }
        }

        public static Minigame GetActive()
        {
            Minigame minigame = null;
            if (m_instance != null)
            {
                minigame = m_instance.m_activeMinigame;
                if (minigame != null)
                {
                    minigame.MusicVolume = ClassicMiniGames.MainGameMusicVolume;
                    minigame.SFxVolume = ClassicMiniGames.MainGameSFXVolume;
                }
            }
            return minigame;
        }

        public static T GetActive<T>() where T : Minigame
        {
            T result = null;
            if (m_instance != null)
            {
                return m_instance.m_activeMinigame as T;
            }
            return result;
        }

        private void OnLeaving()
        {
            // Left without ending, such as after losing the connection.
            if (m_activeMinigame != null)
            {
                CloseMinigame();
            }
        }

        public void ExitMinigame()
        {
            if (m_onlineMinigame == null)
            {
                ClassicMiniGames.AddCoinsToAccount(Instance.PlayerCoins);
            }
            CloseMinigame();
            ContentSceneLoader.LoadWithFeedback("ClassicMiniGames");
            Resources.UnloadUnusedAssets();
        }

        private void CloseMinigame()
        {
            BaseGameController.DestroyInstance();
            m_onlineMinigame = null;
            PlayerCoins = 0;
            m_activeMinigame = null;
            MinigameAssets.ReleaseAfterSceneChange();
        }

        public Color GetPenguinColor()
        {
            try
            {
                object dataEntityCollection = GetServiceInstance("ClubPenguin.Core.CPDataEntityCollection");
                if (dataEntityCollection != null)
                {
                    object localPlayerHandle = GetInstancePropertyValue(dataEntityCollection, "LocalPlayerHandle");
                    if (IsNullHandle(localPlayerHandle))
                    {
                        localPlayerHandle = InvokeInstanceMethod(dataEntityCollection, "FindEntityByName", new object[1] { "LocalPlayer" });
                    }

                    if (!IsNullHandle(localPlayerHandle))
                    {
                        Type avatarDetailsType = FindTypeInDomain("ClubPenguin.AvatarDetailsData");
                        if (avatarDetailsType != null)
                        {
                            object avatarDetails = TryGetComponentGeneric(dataEntityCollection, localPlayerHandle, avatarDetailsType);
                            if (avatarDetails != null)
                            {
                                object bodyColorValue = GetInstancePropertyValue(avatarDetails, "BodyColor");
                                if (bodyColorValue is Color)
                                {
                                    return (Color)bodyColorValue;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception message)
            {
                DisneyMobile.CoreUnitySystems.Logger.LogWarning(this, "GetPenguinColor() reflection failed. Falling back to default. " + message);
            }

            return new Color(0f, 1f, 1f);
        }

        private static Type FindTypeInDomain(string fullName)
        {
            Type type = Type.GetType(fullName);
            if (type != null)
            {
                return type;
            }

            IReadOnlyList<Assembly> assemblies = CurrentAssemblies.GetLoadedAssemblies();
            for (int i = 0; i < assemblies.Count; i++)
            {
                try
                {
                    type = assemblies[i].GetType(fullName);
                    if (type != null)
                    {
                        return type;
                    }
                }
                catch
                {
                }
            }
            return null;
        }

        private static Type FindTypeByShortName(string shortName)
        {
            IReadOnlyList<Assembly> assemblies = CurrentAssemblies.GetLoadedAssemblies();
            for (int i = 0; i < assemblies.Count; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch
                {
                    continue;
                }
                for (int j = 0; j < types.Length; j++)
                {
                    if (types[j] != null && types[j].Name == shortName)
                    {
                        return types[j];
                    }
                }
            }
            return null;
        }

        private static object GetServiceInstance(string serviceInterfaceFullName)
        {
            Type serviceType = FindTypeInDomain("Disney.MobileNetwork.Service");
            if (serviceType == null)
            {
                return null;
            }

            Type targetType = FindTypeInDomain(serviceInterfaceFullName);
            if (targetType == null)
            {
                return null;
            }

            MethodInfo isSet = serviceType.GetMethod("IsSet", BindingFlags.Public | BindingFlags.Static);
            MethodInfo get = serviceType.GetMethod("Get", BindingFlags.Public | BindingFlags.Static);
            if (isSet == null || get == null)
            {
                return null;
            }

            try
            {
                bool flag = (bool)isSet.MakeGenericMethod(targetType).Invoke(null, null);
                if (!flag)
                {
                    return null;
                }
                return get.MakeGenericMethod(targetType).Invoke(null, null);
            }
            catch
            {
                return null;
            }
        }

        private static object GetInstancePropertyValue(object instance, string propertyName)
        {
            if (instance == null)
            {
                return null;
            }

            PropertyInfo property = instance.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property == null)
            {
                return null;
            }

            try
            {
                return property.GetValue(instance, null);
            }
            catch
            {
                return null;
            }
        }

        private static object InvokeInstanceMethod(object instance, string methodName, object[] args)
        {
            if (instance == null)
            {
                return null;
            }

            try
            {
                MethodInfo method = instance.GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
                if (method == null)
                {
                    return null;
                }
                return method.Invoke(instance, args);
            }
            catch
            {
                return null;
            }
        }

        private static bool IsNullHandle(object handle)
        {
            if (handle == null)
            {
                return true;
            }

            try
            {
                PropertyInfo property = handle.GetType().GetProperty("IsNull", BindingFlags.Public | BindingFlags.Instance);
                if (property != null && property.PropertyType == typeof(bool))
                {
                    return (bool)property.GetValue(handle, null);
                }
            }
            catch
            {
            }

            return false;
        }

        private static object TryGetComponentGeneric(object dataEntityCollection, object handle, Type componentType)
        {
            if (dataEntityCollection == null || handle == null || componentType == null)
            {
                return null;
            }

            try
            {
                MethodInfo targetMethod = null;
                MethodInfo[] methods = dataEntityCollection.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo methodInfo = methods[i];
                    if (methodInfo.Name == "TryGetComponent" && methodInfo.IsGenericMethodDefinition)
                    {
                        ParameterInfo[] parameters = methodInfo.GetParameters();
                        if (parameters != null && parameters.Length == 2 && parameters[1].IsOut)
                        {
                            targetMethod = methodInfo;
                            break;
                        }
                    }
                }

                if (targetMethod == null)
                {
                    return null;
                }

                MethodInfo generic = targetMethod.MakeGenericMethod(componentType);
                object[] args = new object[2] { handle, null };
                object result = generic.Invoke(dataEntityCollection, args);
                if (result is bool && (bool)result)
                {
                    return args[1];
                }
            }
            catch
            {
            }

            return null;
        }

        public string GetPenguinName()
        {
            try
            {
                object dataEntityCollection = GetServiceInstance("ClubPenguin.Core.CPDataEntityCollection");
                if (dataEntityCollection != null)
                {
                    object localPlayerHandle = GetInstancePropertyValue(dataEntityCollection, "LocalPlayerHandle");
                    if (IsNullHandle(localPlayerHandle))
                    {
                        localPlayerHandle = InvokeInstanceMethod(dataEntityCollection, "FindEntityByName", new object[1] { "LocalPlayer" });
                    }

                    if (!IsNullHandle(localPlayerHandle))
                    {
                        Type displayNameType = FindTypeInDomain("ClubPenguin.DisplayNameData") ?? FindTypeByShortName("DisplayNameData");
                        if (displayNameType != null)
                        {
                            object displayNameData = TryGetComponentGeneric(dataEntityCollection, localPlayerHandle, displayNameType);
                            string displayName = GetInstancePropertyValue(displayNameData, "DisplayName") as string;
                            if (!string.IsNullOrEmpty(displayName))
                            {
                                return displayName;
                            }
                        }
                    }
                }
            }
            catch (Exception message)
            {
                DisneyMobile.CoreUnitySystems.Logger.LogWarning(this, "GetPenguinName() reflection failed. Falling back to default. " + message);
            }

            return "Penguin";
        }

        public void OnMinigameQuit()
        {
            m_activeMinigame.OnQuit();
        }

        public void OnMinigameEnded()
        {
            if (m_onlineMinigame != null)
            {
                // The server decides what this pays, see OnOnlineCoinsSettled.
                m_onlineMinigame.End(m_activeMinigame.CoinsEarned);
            }
            else
            {
                LastCoinsEarned = m_activeMinigame.CoinsEarned;
                LastCoinsWereDoubled = ClassicMinigameDoubleCoins.IsActive(m_activeMinigame);
                LastCoinsAwarded = LastCoinsEarned * (LastCoinsWereDoubled ? 2 : 1);
            }
            if (m_activeMinigame.CoinsEarned > 0)
            {
                if (m_onlineMinigame == null)
                {
                    PlayerCoins += LastCoinsAwarded;
                }
                UIManager.Instance.OpenScreen("mg_ResultScreen", false, OnResultsClosed, null);
                m_activeMinigame.PauseGame();
            }
            else
            {
                ExitMinigame();
            }
        }

        private void OnResultsClosed(UIControlBase _screen)
        {
            ExitMinigame();
        }
    }
}
