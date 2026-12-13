using ArticleMonitor.Sources.AgenciaPublica;
using ArticleMonitor.Sources.BbcBrasil;
using ArticleMonitor.Sources.BrasilDeFato;
using ArticleMonitor.Sources.G1;
using ArticleMonitor.Sources.InfoMoney;
using ArticleMonitor.Sources.ManualDoUsuario;
using ArticleMonitor.Sources.MeioBit;
using ArticleMonitor.Sources.OAntagonista;

namespace ArticleMonitor.LiveTests;

// One class per source, so each runs on its own and a failure names the source.

public sealed class G1LiveTests(LiveSources sources)
    : SourceLiveTests(sources, G1SourceModule.SourceDefinition, G1SourceModule.Feeds)
{
    public static TheoryData<string> Feeds => LabelsOf(G1SourceModule.Feeds);

    public static TheoryData<string> Hosts => HostsOf(G1SourceModule.SourceDefinition);
}

public sealed class BbcBrasilLiveTests(LiveSources sources)
    : SourceLiveTests(sources, BbcBrasilSourceModule.SourceDefinition, BbcBrasilSourceModule.Feeds)
{
    public static TheoryData<string> Feeds => LabelsOf(BbcBrasilSourceModule.Feeds);

    public static TheoryData<string> Hosts => HostsOf(BbcBrasilSourceModule.SourceDefinition);
}

public sealed class BrasilDeFatoLiveTests(LiveSources sources)
    : SourceLiveTests(sources, BrasilDeFatoSourceModule.SourceDefinition, BrasilDeFatoSourceModule.Feeds)
{
    public static TheoryData<string> Feeds => LabelsOf(BrasilDeFatoSourceModule.Feeds);

    public static TheoryData<string> Hosts => HostsOf(BrasilDeFatoSourceModule.SourceDefinition);
}

public sealed class AgenciaPublicaLiveTests(LiveSources sources)
    : SourceLiveTests(sources, AgenciaPublicaSourceModule.SourceDefinition, AgenciaPublicaSourceModule.Feeds)
{
    public static TheoryData<string> Feeds => LabelsOf(AgenciaPublicaSourceModule.Feeds);

    public static TheoryData<string> Hosts => HostsOf(AgenciaPublicaSourceModule.SourceDefinition);
}

public sealed class MeioBitLiveTests(LiveSources sources)
    : SourceLiveTests(sources, MeioBitSourceModule.SourceDefinition, MeioBitSourceModule.Feeds)
{
    public static TheoryData<string> Feeds => LabelsOf(MeioBitSourceModule.Feeds);

    public static TheoryData<string> Hosts => HostsOf(MeioBitSourceModule.SourceDefinition);
}

public sealed class ManualDoUsuarioLiveTests(LiveSources sources)
    : SourceLiveTests(sources, ManualDoUsuarioSourceModule.SourceDefinition, ManualDoUsuarioSourceModule.Feeds)
{
    public static TheoryData<string> Feeds => LabelsOf(ManualDoUsuarioSourceModule.Feeds);

    public static TheoryData<string> Hosts => HostsOf(ManualDoUsuarioSourceModule.SourceDefinition);
}

public sealed class InfoMoneyLiveTests(LiveSources sources)
    : SourceLiveTests(sources, InfoMoneySourceModule.SourceDefinition, [InfoMoneySourceModule.Feed])
{
    public static TheoryData<string> Feeds => LabelsOf([InfoMoneySourceModule.Feed]);

    public static TheoryData<string> Hosts => HostsOf(InfoMoneySourceModule.SourceDefinition);
}

public sealed class OAntagonistaLiveTests(LiveSources sources)
    : SourceLiveTests(sources, OAntagonistaSourceModule.SourceDefinition, [OAntagonistaSourceModule.Feed])
{
    public static TheoryData<string> Feeds => LabelsOf([OAntagonistaSourceModule.Feed]);

    public static TheoryData<string> Hosts => HostsOf(OAntagonistaSourceModule.SourceDefinition);
}
