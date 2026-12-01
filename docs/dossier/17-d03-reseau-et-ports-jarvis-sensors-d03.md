# 17. D03 Réseau et ports: JArvIs.Sensors/D03

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier C.** Branche: `feature/d03-capteur-reseau`. Livraison: Jour 3.

## 17.1 Objectif

Surveiller les connexions TCP et les ports en écoute, et signaler ce qui sort de l'ordinaire. **Périmètre V1: IPv4 et TCP uniquement** (limite à annoncer).

## 17.2 Fichiers

```text
JArvIs.Sensors/D03/
├─ NetworkSensor.cs        ISensor
├─ TcpTable.cs             appel Windows (P/Invoke)
├─ IpClassifier.cs         IsPublic(IPAddress)
├─ NetworkDetector.cs      IDetector (ModuleCode "D03")
└─ BaselineStore.cs        config/baseline-ports.json
```

## 17.3 Lecture de la table TCP

Toutes les 3 secondes, `GetExtendedTcpTable` donne les connexions avec le processus propriétaire:

```text
internal static class TcpTable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRowOwnerPid
    {
        public uint State, LocalAddr, LocalPort, RemoteAddr, RemotePort,
OwningPid;
    }
    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int
size, bool sort,
        int addressFamily, int tableClass, uint reserved);
    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;
    public static List<TcpConnection> Read()
    {
        var result = new List<TcpConnection>();
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, true, AfInet,
TcpTableOwnerPidAll, 0);
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, true, AfInet,
TcpTableOwnerPidAll, 0) != 0)
                return result;
            int count = Marshal.ReadInt32(buffer);
            IntPtr row = buffer + 4;
            int rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();
            for (int i = 0; i < count; i++, row += rowSize)
            {
                var r = Marshal.PtrToStructure<MibTcpRowOwnerPid>(row);
                result.Add(new TcpConnection((int)r.OwningPid, (int)r.State,
                    new IPAddress(r.LocalAddr), Port(r.LocalPort),
                    new IPAddress(r.RemoteAddr), Port(r.RemotePort)));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }
    // Les ports arrivent en ordre réseau dans les 16 bits de poids faible.
    private static int Port(uint raw) => (int)(((raw & 0xFF) << 8) | ((raw &
0xFF00) >> 8));
}
public sealed record TcpConnection(int ProcessId, int State, IPAddress
LocalAddress,
    int LocalPort, IPAddress RemoteAddress, int RemotePort);
```

États utiles: `2` = en écoute (LISTEN), `5` = établie (ESTABLISHED). À chaque tour, on compare à l'ensemble précédent (clé: processus, adresses, ports): une connexion `5` nouvelle donne `ConnectionOpened`, un port `2` nouveau donne `PortListening`. Le premier tour sert de référence. Le chemin de l'image du processus s'ajoute dans `Data["ImagePath"]` (`Process.GetProcessById(pid).MainModule?.FileName`, `null` si l'accès est refusé).

## 17.4 Détecteur `NetworkDetector`

| RuleId | Gravité | Confiance | Condition |
| --- | --- | --- | --- |
| D03-LISTEN-NEW | Medium (High si l'image est dans un emplacement à risque) | 0,5 (0,7) | port en écoute absent de baseline-ports.json, ouvert sur 0.0.0.0 |
| D03-CONN-RARE-PORT | Low | 0,3 | connexion vers une IP publique sur un port absent de: 53, 80, 123, 443, 465, 587, 993, 995 |
| D03-CONN-UNKNOWN-APP | Low | 0,2 | connexion vers une IP publique depuis un programme dont l'image n'est ni sous %ProgramFiles%, ni sous %ProgramFiles(x86)%, ni sous %WINDIR% |
| D03-BEACONING | Medium | 0,5 | au moins 5 connexions vers la même IP et le même port, depuis le même processus, en 5 minutes, avec des intervalles réguliers (écart-type inférieur à 10 % de la moyenne) |

`D03-CONN-UNKNOWN-APP` est un **signal faible**: il pèse presque rien seul (15 × 0,2 = 3 points) mais, rattaché à un incident par la corrélation, il ajoute le bonus « module supplémentaire » du 10.3. Les IP signalées comme dangereuses sont l'affaire de D09 (`D09-REP-BAD-IP`): D03 ne fait **aucun** appel à D09.

Baseline: au premier démarrage du service, la liste des ports en écoute est écrite dans `config/baseline-ports.json`. Seul un administrateur la modifie ensuite.

`IpClassifier.IsPublic` renvoie faux pour: loopback, `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, lien-local `169.254.0.0/16`, multicast, `0.0.0.0`. Les adresses de documentation `203.0.113.0/24` sont **publiques** pour jArvIs: elles servent aux démonstrations (on peut les bloquer sans danger, elles ne sont routées nulle part).

## 17.5 Tests et « Terminé »

- `IpClassifier`: tableau d'adresses privées, publiques, de documentation;
- conversion des ports (octets inversés): `0x5000` donne 80, `0xBB01` donne 443;
- comparaison de deux tours: une connexion ajoutée donne un seul événement, une connexion disparue aucun;
- balisage: cinq connexions à 60 s d'intervalle constant déclenchent `D03-BEACONING`, des intervalles aléatoires non;
- règle `D03-LISTEN-NEW` avec une baseline fabriquée;
- manuel, dans la VM: ouvrir un petit serveur en écoute sur un port libre:
- `PortListening` puis `D03-LISTEN-NEW` dans le journal;
- **Terminé** quand ces tests passent et que le service installé (compte SYSTEM) voit les connexions de l'utilisateur.
