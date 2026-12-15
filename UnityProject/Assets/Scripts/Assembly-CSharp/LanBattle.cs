using System.IO;
using UnityEngine;

// Only the host resolves collisions, scoring and time. The guest renders both
// fighters from host poses and runs their animation events for local effects.
internal sealed class LanBattle
{
    private readonly TCPConnection tcp;
    private readonly Fighter[] players;
    private readonly Camera camera;
    private InputSet last;
    private float nextFrame, nextInput;
    private bool received;

    public LanBattle(GameController game, TCPConnection tcp)
    {
        this.tcp = tcp;
        camera = BattleSceneSingleton.i.cameraManager.GetComponent<Camera>();
        players = new[] { new Fighter(game.hostPlayer), new Fighter(game.guestPlayer) };
    }

    public void SendControls(InputSet input)
    {
        if (input.Equals(last) && Time.unscaledTime < nextInput) return;
        tcp.CreateAndSendMessage(NetFastEvent.GuestInputs, input.x, input.y, input.a, input.b, input.s);
        last = input;
        nextInput = Time.unscaledTime + .1f;
    }

    public void Tick(bool host)
    {
        if (host && Time.unscaledTime >= nextFrame)
        {
            nextFrame = Time.unscaledTime + 1f / 30f;
            using (var stream = new MemoryStream(128))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((byte)NetFastEvent.PlayersPositions);
                writer.Write(Score.score.time);
                writer.Write(Score.score.playerPoints);
                writer.Write(Score.score.enemyPoints);
                foreach (var fighter in players) fighter.Write(writer);
                tcp.SendByteMessage(stream.ToArray());
            }
        }
        if (!host && received)
            foreach (var fighter in players) fighter.Apply();
        if (camera && !Score.score.battleFinish)
            LocalOfflineSplitScreen.UpdateCamera(camera.transform, players[host ? 0 : 1].body, players[host ? 1 : 0].body);
    }

    public void Read(byte[] data)
    {
        if (data.Length != 13 + Fighter.Bytes * 2) return;
        using (var reader = new BinaryReader(new MemoryStream(data)))
        {
            reader.ReadByte();
            var score = Score.score;
            score.time = reader.ReadInt32();
            score.playerPoints = reader.ReadInt32();
            score.enemyPoints = reader.ReadInt32();
            score.UpdateScore();
            score.timeText.text = Utilities.i.GetTimeAsString(score.time);
            if (score.time <= 30) score.timeBG.color = score.alertColor;
            foreach (var fighter in players) fighter.Read(reader);
            received = true;
        }
    }

    private sealed class Fighter
    {
        public const int Bytes = 12 * 4 + 3;
        public readonly Transform body;
        private readonly Animator anim;
        private readonly DamageOnCollision damage;
        private Vector3 position;
        private float yaw;
        private int state;
        private float progress, sampled;
        private bool snap;

        public Fighter(GameObject fighter)
        {
            body = fighter.transform;
            anim = fighter.GetComponent<Animator>();
            damage = fighter.GetComponent<DamageOnCollision>();
        }

        public void Write(BinaryWriter writer)
        {
            var p = body.position;
            writer.Write(p.x);
            writer.Write(p.y);
            writer.Write(p.z);
            writer.Write(body.eulerAngles.y);
            writer.Write(damage.Damage);
            writer.Write(damage.shieldDamage);
            writer.Write(damage.specialCharge);
            var current = anim.IsInTransition(0) ? anim.GetNextAnimatorStateInfo(0) : anim.GetCurrentAnimatorStateInfo(0);
            writer.Write(current.fullPathHash);
            writer.Write(current.normalizedTime);
            writer.Write(anim.GetFloat("SHorizontal"));
            writer.Write(anim.GetFloat("SVertical"));
            writer.Write(anim.speed);
            writer.Write(anim.GetBool("Stunned"));
            writer.Write(anim.GetBool("Weak"));
            writer.Write(anim.GetBool("Blocking"));
        }

        public void Read(BinaryReader reader)
        {
            position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            yaw = reader.ReadSingle();
            var health = reader.ReadSingle();
            var shield = reader.ReadSingle();
            bool opponent = body.gameObject == GameController.i.guestPlayer;
            if (health != damage.Damage)
            {
                damage.SetDamageOnline(health);
                if (health <= 0) StatsController.i.RestoreHealth(opponent);
                else StatsController.i.SetHealth(health, opponent);
            }
            if (shield != damage.shieldDamage)
            {
                damage.shieldDamage = shield;
                StatsController.i.SetShieldBar(shield, opponent);
            }
            damage.specialCharge = reader.ReadSingle();
            int hash = reader.ReadInt32();
            float time = reader.ReadSingle();
            snap |= hash != state || time < progress - .1f;
            state = hash;
            progress = time;
            sampled = Time.time;
            float x = reader.ReadSingle(), y = reader.ReadSingle();
            anim.SetFloat("SHorizontal", x);
            anim.SetFloat("SVertical", y);
            anim.SetFloat("Horizontal", x);
            anim.SetFloat("Vertical", y);
            anim.speed = reader.ReadSingle();
            anim.SetBool("Stunned", reader.ReadBoolean());
            anim.SetBool("Weak", reader.ReadBoolean());
            anim.SetBool("Blocking", reader.ReadBoolean());
        }

        public void Apply()
        {
            float blend = (position - body.position).sqrMagnitude > 4f ? 1f : 1f - Mathf.Exp(-45f * Time.unscaledDeltaTime);
            body.SetPositionAndRotation(Vector3.Lerp(body.position, position, blend), Quaternion.Euler(0, yaw, 0));
            var current = anim.GetCurrentAnimatorStateInfo(0);
            float expected = progress + (Time.time - sampled) * anim.speed / Mathf.Max(.01f, current.length);
            if (state != 0 && (snap || current.fullPathHash != state || Mathf.Abs(current.normalizedTime - expected) > .18f)
                && anim.HasState(0, state))
                anim.Play(state, 0, snap ? progress : expected);
            snap = false;
        }
    }
}
