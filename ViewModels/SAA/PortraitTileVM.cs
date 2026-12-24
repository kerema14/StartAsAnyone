using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection.ImageIdentifiers;
using TaleWorlds.Library;

namespace StartAsAnyone
{
    /// <summary>Small portrait square used for leaders, family, friends and rivals.</summary>
    public class PortraitTileVM : SAAViewModel
    {
        private readonly Action<PortraitTileVM>? _onSelect;

        private CharacterImageIdentifierVM? _portrait;
        private string _nameText = string.Empty;
        private string _subText = string.Empty;
        private bool _isLeader;
        private bool _isChild;
        private bool _isDead;
        private bool _isSelected;

        public Hero? Hero { get; }

        public PortraitTileVM(Hero? hero, string subText = "", Action<PortraitTileVM>? onSelect = null)
        {
            Hero = hero;
            _onSelect = onSelect;
            SubText = subText ?? string.Empty;

            Portrait = Guard.PortraitOf(hero);
            if (hero?.CharacterObject != null)
            {
                NameText = hero.Name?.ToString() ?? string.Empty;
                IsLeader = hero.IsFactionLeader || hero.IsClanLeader;
                IsDead = !hero.IsAlive;
                IsChild = FaceGen.GetMaturityTypeWithAge(hero.Age) <= BodyMeshMaturityType.Child;
            }
        }

        /// <summary>False for people who are only shown, like the dead and children.</summary>
        [DataSourceProperty] public bool CanSelect => _onSelect != null;

        public void ExecuteSelect() => _onSelect?.Invoke(this);

        public void ExecuteBeginHint() => Guard.ShowHeroTooltip(Hero);

        public void ExecuteEndHint() => MBInformationManager.HideInformations();

        [DataSourceProperty]
        public CharacterImageIdentifierVM? Portrait
        {
            get => _portrait;
            set => SetRef(ref _portrait, value);
        }

        [DataSourceProperty]
        public string NameText
        {
            get => _nameText;
            set => SetString(ref _nameText, value);
        }

        [DataSourceProperty]
        public string SubText
        {
            get => _subText;
            set => SetString(ref _subText, value);
        }

        [DataSourceProperty]
        public bool IsLeader
        {
            get => _isLeader;
            set => SetBool(ref _isLeader, value);
        }

        [DataSourceProperty]
        public bool IsChild
        {
            get => _isChild;
            set => SetBool(ref _isChild, value);
        }

        [DataSourceProperty]
        public bool IsDead
        {
            get => _isDead;
            set => SetBool(ref _isDead, value);
        }

        [DataSourceProperty]
        public bool IsSelected
        {
            get => _isSelected;
            set => SetBool(ref _isSelected, value);
        }
    }
}
