using System.Collections.Generic;
using Managers.Objects;
using UnityEngine;

namespace Generators.ObjectGenerator
{
    public class ObjectPool
    {
        private readonly GameObject prefab;
        private readonly Transform transformRoot;
        private readonly Queue<GameObject> objectPool;

        public ObjectPool(GameObject prefab, Transform poolRoot)
        {
            this.prefab = prefab;
            transformRoot = poolRoot;

            objectPool = new Queue<GameObject>();
        }

        public GameObject Get(Vector3 position, Quaternion rotation, Transform parent)
        {
            // A cold pool must also obey the scheduler's activation limit.
            if (objectPool.Count == 0)
            {
                GameObject instance = Object.Instantiate(prefab, position, rotation, parent);
                instance.AddComponent<PooledObject>().Prefab = prefab;
                instance.SetActive(true);
                return instance;
            }

            GameObject gameObject = objectPool.Dequeue();
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.SetPositionAndRotation(position, rotation);
            gameObject.SetActive(true);

            return gameObject;
        }

        public void Return(GameObject gameObject)
        {
            gameObject.SetActive(false);
            gameObject.transform.SetParent(transformRoot, false);
            objectPool.Enqueue(gameObject);
        }
    }
}
