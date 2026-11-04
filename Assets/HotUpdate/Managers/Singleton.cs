using UnityEngine;

namespace Managers
{
    public class Singleton<T> : MonoBehaviour where T : Singleton<T>
    {
        private static T _instance;

        public static T Instance => _instance;

        protected virtual void Awake()
        {
            if (_instance == null)
            {
                _instance = (T)this;
                DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }

    public class SceneSingleton<T> : MonoBehaviour where T : SceneSingleton<T>
    {
        private static T _instance;
        
        public static T Instance => _instance;

        protected virtual void Awake()
        {
            if (_instance == null)
                _instance = (T)this;
            else  if (_instance != this)
                Destroy(gameObject);
        }

        protected virtual void OnDestroy()
        {
            if (_instance == this) 
                _instance = null;
        }
    }
}