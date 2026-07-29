namespace Sodalis.Personality;

public sealed record MicaSessionQualitySnapshot(
    int EvaluatedTurns,
    int SubstantiveTurns,
    int LoreAndCausalityTurns,
    int ExpressiveSubstantiveTurns,
    int PlayfulSubstantiveTurns,
    int SocialSubstantiveTurns,
    int ServiceNarrationTurns,
    int StageDirectionTurns,
    int QuestionDominatedTurns,
    int ExpletiveTurns,
    double AverageQualityScore,
    int ConciseInformationDenseTurns,
    double AverageSubstanceMarkersPerTurn);

public sealed class MicaSessionQualityMetrics
{
    private readonly object _gate = new();
    private int _evaluatedTurns;
    private int _substantiveTurns;
    private int _loreAndCausalityTurns;
    private int _expressiveSubstantiveTurns;
    private int _playfulSubstantiveTurns;
    private int _socialSubstantiveTurns;
    private int _serviceNarrationTurns;
    private int _stageDirectionTurns;
    private int _questionDominatedTurns;
    private int _expletiveTurns;
    private int _qualityScoreTotal;
    private int _conciseInformationDenseTurns;
    private int _substanceMarkerTotal;

    public MicaSessionQualitySnapshot Observe(
        MicaResponseEvaluation response,
        MicaConversationContinuityEvaluation continuity)
    {
        lock (_gate)
        {
            _evaluatedTurns++;
            _qualityScoreTotal += continuity.AdjustedQualityScore;
            _substanceMarkerTotal += response.SubstanceMarkerCount;
            var substantive = response.WordCount >= 12
                && response.SubstanceMarkerCount >= 1;
            if (substantive)
            {
                _substantiveTurns++;
                if (response.SubstanceMarkerCount >= 1
                    && response.CausalMarkerCount >= 1)
                {
                    _loreAndCausalityTurns++;
                    if (response.WordCount <= 54)
                    {
                        _conciseInformationDenseTurns++;
                    }
                }

                if (response.HasExpressiveVocalization)
                {
                    _expressiveSubstantiveTurns++;
                }

                if (response.HasHumorBeat)
                {
                    _playfulSubstantiveTurns++;
                }

                if (response.HasRelationshipOrHumorBeat)
                {
                    _socialSubstantiveTurns++;
                }
            }

            _serviceNarrationTurns += response.HasForbiddenProcessNarration ? 1 : 0;
            _stageDirectionTurns += response.HasStageDirection ? 1 : 0;
            _questionDominatedTurns += response.IsQuestionDominated ? 1 : 0;
            _expletiveTurns += response.ExpletiveCount > 0 ? 1 : 0;
            return SnapshotUnsafe();
        }
    }

    public MicaSessionQualitySnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return SnapshotUnsafe();
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _evaluatedTurns = 0;
            _substantiveTurns = 0;
            _loreAndCausalityTurns = 0;
            _expressiveSubstantiveTurns = 0;
            _playfulSubstantiveTurns = 0;
            _socialSubstantiveTurns = 0;
            _serviceNarrationTurns = 0;
            _stageDirectionTurns = 0;
            _questionDominatedTurns = 0;
            _expletiveTurns = 0;
            _qualityScoreTotal = 0;
            _conciseInformationDenseTurns = 0;
            _substanceMarkerTotal = 0;
        }
    }

    private MicaSessionQualitySnapshot SnapshotUnsafe() =>
        new(
            _evaluatedTurns,
            _substantiveTurns,
            _loreAndCausalityTurns,
            _expressiveSubstantiveTurns,
            _playfulSubstantiveTurns,
            _socialSubstantiveTurns,
            _serviceNarrationTurns,
            _stageDirectionTurns,
            _questionDominatedTurns,
            _expletiveTurns,
            _evaluatedTurns == 0
                ? 0
                : (double)_qualityScoreTotal / _evaluatedTurns,
            _conciseInformationDenseTurns,
            _evaluatedTurns == 0
                ? 0
                : (double)_substanceMarkerTotal / _evaluatedTurns);
}
