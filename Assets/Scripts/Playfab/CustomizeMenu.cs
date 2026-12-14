using UnityEngine;
using UnityEngine.UI;

public class CustomizeMenu : MonoBehaviour
{
    Button topHatButton;
    Button beanieButton;
    Button noneButton;

    void Start()
    {
        topHatButton = transform.Find("TopHatButton").GetComponent<Button>();
        beanieButton = transform.Find("BeanieButton").GetComponent<Button>();
        noneButton = transform.Find("NoneButton").GetComponent<Button>();

        topHatButton.onClick.AddListener(OnTopHatClick);
        beanieButton.onClick.AddListener(OnBeanieClick);
        noneButton.onClick.AddListener(OnNoneClick);
    }

    // gets reference on button click to guarantee the manager has loaded in by this point
    void OnTopHatClick()
    {
        CosmeticsManager manager = GameObject.Find("CosmeticsManager(Clone)").GetComponent<CosmeticsManager>();
        manager.changeHat(CosmeticsManager.hatsList.topHat);
        Debug.Log(manager.currentHat);
    }

    void OnBeanieClick()
    {
        CosmeticsManager manager = GameObject.Find("CosmeticsManager(Clone)").GetComponent<CosmeticsManager>();
        manager.changeHat(CosmeticsManager.hatsList.beanie);
        Debug.Log(manager.currentHat);
    }

    void OnNoneClick()
    {
        CosmeticsManager manager = GameObject.Find("CosmeticsManager(Clone)").GetComponent<CosmeticsManager>();
        manager.changeHat(CosmeticsManager.hatsList.none);
        Debug.Log(manager.currentHat);
    }
}
