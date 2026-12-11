using TMPro;
using UnityEngine;

/// <summary>
/// Lightweight top-level HUD for money and satisfaction.
/// Order waiting/active lists live in OrderUI.
/// </summary>
public class GameplayHud : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI moneyText;
    [SerializeField] private TextMeshProUGUI satisfactionText;
    [SerializeField] private TextMeshProUGUI patienceText;
    [SerializeField] private UnityEngine.UI.Image patienceFill;

    private void Update()
    {
        GameSession session = GameSession.Instance;
        if (session != null)
        {
            if (moneyText != null)
                moneyText.text = "$" + session.Money.ToString("0.00");
            if (satisfactionText != null)
                satisfactionText.text = "Happy: " + session.SatisfactionScore;
        }

        if (patienceText != null)
            patienceText.text = "";
        if (patienceFill != null)
        {
            patienceFill.fillAmount = 0f;
            patienceFill.enabled = false;
        }
    }
}
