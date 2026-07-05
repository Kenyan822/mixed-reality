# Room Beats — 発表原稿(英語・3人・5分)

- 目安: **合計 約5分**(S1: 1分40秒 / S2: 1分40秒 / S3: 1分40秒)。
- ゆっくり話して 1人あたり約250語に調整済み。`[Slide N]` でスライドを送る。
- *斜体* は舞台指示(読まない)。デモはS3パートに含む(長引いたら結論を短縮)。

---

## Speaker 1 — Concept(Slides 1–4 / 約1分40秒)

**[Slide 1 — Title]**
Hello everyone. We are Team Room Beats, and today we present our mixed-reality
rhythm game: **Room Beats**.

**[Slide 2 — Concept]**
Here is the idea in one sentence: *your room becomes the instrument.*
We take everyday objects — a cup, a book, your desk — and turn each one into
a drum pad. 3D notes fly through your room toward those real objects,
just like Taiko no Tatsujin. When a note arrives, you hit the actual object.

Why real objects? Because that is the one thing a screen can never fake.
When you strike a real cup, you *feel* the impact. This is passive haptics —
we get force feedback with no motors, no gloves, and no controllers.

**[Slide 3 — MR Design]**
This project is built directly from the concepts of this course.
The display is **video see-through**: the webcam view becomes the stage.
For **registration**, we anchor virtual pads to real objects using YOLO
object detection. And the core is a **cross-modal illusion**: the flying
note, the physical impact, and the instrument sound all fuse into one
strong feeling — "I played that."

**[Slide 4 — You are the drummer]**
And here is our favorite trick. Our AI splits the song into four stems:
drums, bass, vocals, and other instruments. Then we *turn down* the parts
you play — drums to twelve percent. Every time you hit an object, the real
drum sound from that very song plays back at full volume.
So if you play well, the full song exists. If you miss… your part falls
silent. **The music is incomplete without you.**
Now, Speaker 2 will explain how this works. *(→交代)*

---

## Speaker 2 — Technology(Slides 5–7 / 約1分40秒)

**[Slide 5 — System]**
Thank you. The whole system runs on one laptop and one webcam —
no special hardware.

The webcam image is rendered in three layers: video background, 3D notes,
and UI. For object anchoring, YOLOv8n runs on Unity's Inference Engine.
We detect **once**, lock the pads onto the objects, and then stop inference —
that keeps gameplay at a smooth sixty frames per second on a laptop.
Hits are detected by frame differencing: fast hand motion inside a pad region
fires the hit.

One key lesson: our PERFECT window is only forty-five milliseconds, which is
much finer than one video frame. So all timing runs on the **audio DSP clock**,
never on the game frame clock. That is the golden rule of rhythm games.

**[Slide 6 — Music pipeline]**
For the music, we built **songforge** — a fully generic pipeline.
Drop in any MP3. Demucs separates the stems. Librosa tracks the beat —
for our demo song it detected 114.8 BPM, and the true value is 115.
Then we detect onsets per stem, classify drum hits into kick, snare, and
hi-hat by frequency band, and a difficulty engine quantizes everything
onto the beat grid. The strongest accents become BIG notes worth double score.
Result: 184 notes, zero minutes of manual charting.

**[Slide 7 — Game feel]**
Finally, we invested heavily in arcade-style feedback: glowing gem notes,
lane light-beams, shrinking approach rings, shockwaves, and screen shake.
This is not decoration — feedback within one hundred milliseconds is what
makes timing feel *fair*. Now let's see it live. *(→交代)*

---

## Speaker 3 — Demo & Conclusion(Slides 8–10 / 約1分40秒+デモ)

**[Slide 8 — Demo]**
Let's play. *(ゲーム画面へ切替。実物のコップと本にパッドを配置 → Funky Chunk開始)*

*(プレイ中に実況)* Notice two things. First, the notes fly toward the real
cup and the real book on our desk. Second, listen to the drums — they are
almost silent. Every drum sound you hear now is created by our player's
hands, live. *(30〜60秒プレイ。 リザルト画面が出たらランクを見せる)*

*(トラブル時)* — In case the camera is shy today, we also have virtual pads
and keyboard mode. Demos deserve risk management.

**[Slide 9 — Findings]**
What did we learn? First: synchronization is everything. All stems are
scheduled on the audio clock at sample accuracy; even one frame of drift
kills the groove. Second, and more interesting: perception is forgiving.
Our hand detection is simple, but when sound and touch agree, your brain
says "I drummed" — that is the cross-modal effect from class, working for us.

Of course there are limits: the motion threshold needs tuning per room, and
if the camera moves, pads drift. Our next steps are Vuforia tracking,
MediaPipe fingertip detection, and multiplayer jam sessions.

**[Slide 10 — Conclusion]**
To conclude: the room is the controller, and the player completes the music.
We believe mixed reality is at its best when it doesn't just overlay
the real world — it *touches* it.
Thank you very much — and after class, come play a song with us.

---

## 想定Q&A(準備用)

- **Q: レイテンシは?** → Hit detection runs per frame (~16 ms) and judgment
  uses the audio DSP clock, so total input-to-judge latency is well under our
  90 ms GREAT window. Sound playback via PlayOneShot is effectively immediate.
- **Q: 任意の曲で本当に動く?** → Yes. The pipeline has no song-specific code:
  stem separation, beat tracking, onset classification, and difficulty rules
  are all generic. We generated charts for two songs with different genres.
- **Q: なぜVuforiaを使わなかった?** → We prioritized a robust webcam MVP first;
  YOLO anchoring is our own registration study. Vuforia is the planned upgrade.
- **Q: 著作権は?** → Demo songs are Kevin MacLeod, Creative Commons BY 4.0,
  credited on the last slide.
