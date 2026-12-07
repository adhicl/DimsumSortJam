using UnityEngine;

namespace Controllers
{
    public class SoundController : MonoBehaviour
    {
        [SerializeField] AudioSource audioSource;
        public AudioClip[] startDragClip;
        public AudioClip endDragClip;
        public AudioClip[] successClip;

        public AudioClip usePowerUpClip;
        public AudioClip popupOpenClip;
        public AudioClip basketOpenClip;
        public AudioClip buttonClickClip;
        public AudioClip bikeBellClip;
        public AudioClip bikeMoveClip;
        public AudioClip finishSuccessClip;
        public AudioClip finishOverClip;

        public AudioClip[] bubbleSoundClips;
        public AudioClip[] whooshSoundClips;

        [Tooltip("Ice cracking as a match frees the frozen jajanan. Optional - a bubble clip is " +
                 "used until one is assigned, so the thaw is never silent.")]
        public AudioClip unfreezeClip;

        [Header("Home and rewards")]
        [Tooltip("The heart floating up over a served customer on Home. Falls back to a bubble.")]
        public AudioClip[] loveClips;
        [Tooltip("Short ticks as a collection count goes up after a win, pitched up as the bar fills.")]
        public AudioClip[] fillTickClips;
        [Tooltip("Played once as each jajanan's bar starts filling on the win screen's collection step. " +
                 "Falls back to the fill ticks when unassigned.")]
        public AudioClip collectionGainClip;

        [Header("Decor")]
        [Tooltip("A decor prop landing in the diorama. Falls back to a bubble.")]
        public AudioClip[] decorLandClips;
        [Tooltip("A decor stage finished arriving (with the confetti). Falls back to the success clip.")]
        public AudioClip decorCompleteClip;
        [Tooltip("A decor area's progress bar filling up. Different from the collection ticks.")]
        public AudioClip barFillClip;

        private AudioSource _tickSource;
        private float _nextTickAt;

        #region singleton
        public static SoundController Instance { get; private set; }

        private void Awake() 
        { 
            // If there is an instance, and it's not me, delete myself.
    
            if (Instance != null && Instance != this) 
            { 
                Destroy(this); 
            } 
            else 
            { 
                Instance = this; 
            } 
        }
        #endregion
        
        public void PlayStartDragClip()
        {
            int random = Random.Range(0, startDragClip.Length);
            audioSource.PlayOneShot(startDragClip[random]);
        }

        public void PlayStopDragClip()
        {
            audioSource.PlayOneShot(endDragClip);
        }

        public void PlayPowerUpClip()
        {
            audioSource.PlayOneShot(usePowerUpClip);
        }

        public void PlaySuccessClip()
        {
            audioSource.PlayOneShot(successClip[Random.Range(0, successClip.Length)]);
        }

        public void PlayFinishSuccessClip()
        {
            audioSource.PlayOneShot(finishSuccessClip);
        }

        public void PlayFinishOverClip()
        {
            audioSource.PlayOneShot(finishOverClip);
        }

        public void PlayOpenPopupClip()
        {
            audioSource.PlayOneShot(popupOpenClip);
        }

        public void PlayButtonClickClip()
        {
            audioSource.PlayOneShot(buttonClickClip);
        }

        public void PlayBubbleSoundClips()
        {
            audioSource.PlayOneShot(bubbleSoundClips[Random.Range(0, bubbleSoundClips.Length)]);
        }

        public void PlayWhooshSoundClips()
        {
            audioSource.PlayOneShot(whooshSoundClips[Random.Range(0, whooshSoundClips.Length)]);
        }

        /// <summary>
        /// The ice breaking when a match frees the frozen pieces. Falls back to a bubble rather
        /// than going quiet, because the thaw hands the player back pieces they could not move -
        /// that has to be heard, and an unassigned clip should not be the reason it is not.
        /// </summary>
        public void PlayUnfreezeClip()
        {
            if (unfreezeClip != null)
            {
                audioSource.PlayOneShot(unfreezeClip);
                return;
            }

            if (bubbleSoundClips != null && bubbleSoundClips.Length > 0) PlayBubbleSoundClips();
        }

        public void PlayLoveClip()
        {
            if (loveClips != null && loveClips.Length > 0)
                audioSource.PlayOneShot(loveClips[Random.Range(0, loveClips.Length)]);
            else
                PlayBubbleSoundClips();
        }

        /// <summary>
        /// One tick of a count going up; <paramref name="fill"/> (0..1) raises the pitch as the
        /// bar fills. Ticks closer than 50 ms apart are dropped, so several bars filling at once
        /// don't turn into a buzz. Played on its own source, so the pitch never touches other sounds.
        /// </summary>
        public void PlayFillTick(float fill)
        {
            if (fillTickClips == null || fillTickClips.Length == 0) return;
            if (Time.unscaledTime < _nextTickAt) return;
            _nextTickAt = Time.unscaledTime + 0.05f;

            if (_tickSource == null)
            {
                _tickSource = gameObject.AddComponent<AudioSource>();
                _tickSource.playOnAwake = false;
                _tickSource.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
                _tickSource.volume = audioSource.volume;
                _tickSource.spatialBlend = audioSource.spatialBlend;
            }
            _tickSource.pitch = Mathf.Lerp(0.9f, 1.6f, Mathf.Clamp01(fill));
            _tickSource.PlayOneShot(fillTickClips[Random.Range(0, fillTickClips.Length)]);
        }

        /// <summary>True when the collection bars have their own gain sound instead of ticks.</summary>
        public bool HasCollectionGain => collectionGainClip != null;

        /// <summary>The XP-style gain as a collection bar starts going up after a win.</summary>
        public void PlayCollectionGain()
        {
            if (collectionGainClip != null) audioSource.PlayOneShot(collectionGainClip);
        }

        public void PlayDecorLand()
        {
            if (decorLandClips != null && decorLandClips.Length > 0)
                audioSource.PlayOneShot(decorLandClips[Random.Range(0, decorLandClips.Length)]);
            else
                PlayBubbleSoundClips();
        }

        public void PlayDecorComplete()
        {
            if (decorCompleteClip != null) audioSource.PlayOneShot(decorCompleteClip);
            else PlaySuccessClip();
        }

        public void PlayBarFill()
        {
            if (barFillClip != null) audioSource.PlayOneShot(barFillClip);
        }

        public void PlayBasketOpenClip()
        {
            audioSource.PlayOneShot(basketOpenClip);
        }

        public void PlayBikeBellSoundClips()
        {
            audioSource.PlayOneShot(bikeBellClip);
        }

        public void PlayBikeMoveSoundClips()
        {
            audioSource.PlayOneShot(bikeMoveClip);
        }
    }
}