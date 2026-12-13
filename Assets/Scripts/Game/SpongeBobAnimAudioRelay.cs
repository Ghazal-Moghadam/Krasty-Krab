using UnityEngine;

/// <summary>
/// Animation-event target for SpongeBob one-shot audio.
/// Independent of background music. Safe when clip is unassigned.
/// </summary>
public class SpongeBobAnimAudioRelay : MonoBehaviour
{
    [SerializeField] private AudioClip overrideClip;

    /// <summary>Call from an Animation Event. Does nothing if audio is disabled or clip missing.</summary>
    public void PlaySpongeBobAnimAudio()
    {
        AudioSettingsManager audio = AudioSettingsManager.EnsureExists();
        if (overrideClip != null)
            audio.SetSpongeBobAnimClip(overrideClip);
        audio.PlaySpongeBobAnimAudio();
    }
}
